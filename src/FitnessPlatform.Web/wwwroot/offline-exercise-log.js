const databaseName = "reppath-offline-exercises";
const connections = new WeakMap();

function requestResult(request) {
    return new Promise((resolve, reject) => {
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

async function database() {
    const request = indexedDB.open(databaseName, 4);
    request.onupgradeneeded = event => {
        if (event.oldVersion < 1) {
            request.result.createObjectStore("keys");
            request.result.createObjectStore("entries", { keyPath: ["account", "entryId"] })
                .createIndex("account", "account");
        }
        if (event.oldVersion < 2) request.result.createObjectStore("plan");
        if (event.oldVersion < 3) {
            request.result.createObjectStore("history");
            request.result.createObjectStore("changes", { keyPath: ["account", "id"] }).createIndex("account", "account");
        }
        if (event.oldVersion < 4)
            request.result.createObjectStore("planWorkouts", { keyPath: ["account", "id"] })
                .createIndex("account", "account");
    };
    return requestResult(request);
}

async function transaction(store, mode, action) {
    const db = await database();
    try {
        const tx = db.transaction(store, mode);
        const complete = new Promise((resolve, reject) => {
            tx.oncomplete = resolve;
            tx.onabort = () => reject(tx.error);
            tx.onerror = () => reject(tx.error);
        });
        const request = action(tx.objectStore(store));
        const [value] = await Promise.all([request ? requestResult(request) : undefined, complete]);
        return value;
    } finally {
        db.close();
    }
}

function keyFor(account) {
    return navigator.locks.request(databaseName, async () => {
        let key = await transaction("keys", "readonly", store => store.get(account));
        if (!key) {
            key = await crypto.subtle.generateKey({ name: "AES-GCM", length: 256 }, false, ["encrypt", "decrypt"]);
            await transaction("keys", "readwrite", store => store.add(key, account));
        }
        return key;
    });
}

export async function read(account) {
    const key = await transaction("keys", "readonly", store => store.get(account));
    if (!key) return [];
    const entries = await transaction("entries", "readonly", store => store.index("account").getAll(account));
    return Promise.all(entries.map(async item => {
        return decryptEntry(key, item);
    }));
}

async function decryptEntry(key, item) {
    const data = await crypto.subtle.decrypt({ name: "AES-GCM", iv: item.iv }, key, item.payload);
    return JSON.parse(new TextDecoder().decode(data));
}

export function beginUpload(account, entryId) {
    return navigator.locks.request(databaseName, async () => {
        const item = await transaction("entries", "readonly", store => store.get([account, entryId]));
        if (!item) return null;
        const key = await transaction("keys", "readonly", store => store.get(account));
        const entry = await decryptEntry(key, item);
        if (!item.attempted)
            await transaction("entries", "readwrite", store => store.put({ ...item, attempted: true }));
        return entry;
    });
}

export async function readTrustedDrafts() {
    const plan = await readPlan();
    if (!plan) return [];
    const saved = await transaction("plan", "readonly", store => store.get("current"));
    if (!saved) return [];
    const account = saved.account;
    const key = await transaction("keys", "readonly", store => store.get(account));
    if (!key) return [];
    const items = await transaction("entries", "readonly", store => store.index("account").getAll(account));
    return Promise.all(items.map(async item => ({
        account, entry: await decryptEntry(key, item), attempted: Boolean(item.attempted), revision: item.revision ?? 0
    })));
}

export function changeTrustedDraft(draft, replacement) {
    return navigator.locks.request(databaseName, async () => {
        if (!await readPlan()) return false;
        const current = await transaction("plan", "readonly", store => store.get("current"));
        if (current?.account !== draft.account) return false;
        const index = [draft.account, draft.entry.entryId];
        const item = await transaction("entries", "readonly", store => store.get(index));
        if (!item || item.attempted || (item.revision ?? 0) !== draft.revision) return false;
        if (replacement === null) {
            await transaction("entries", "readwrite", store => store.delete(index));
        } else {
            const key = await transaction("keys", "readonly", store => store.get(draft.account));
            const iv = crypto.getRandomValues(new Uint8Array(12));
            const payload = await crypto.subtle.encrypt({ name: "AES-GCM", iv }, key,
                new TextEncoder().encode(JSON.stringify({ ...draft.entry, sets: replacement })));
            await transaction("entries", "readwrite", store => store.put({
                ...item, iv, payload, revision: draft.revision + 1
            }));
        }
        return true;
    });
}

export function acknowledge(account, id) {
    return transaction("entries", "readwrite", store => store.delete([account, id]));
}

export function clearStatus(panel) {
    const status = panel?.querySelector("[data-local-status]");
    if (status) status.textContent = "";
}

export function detach(panel) {
    connections.get(panel)?.abort();
    connections.delete(panel);
}

export async function enable(panel, account, exerciseId, tracking, callback) {
    if (!navigator.locks || !crypto.subtle) throw new Error("Secure offline storage is unavailable.");
    await keyFor(account);
    const controls = panel.querySelector("[data-offline-controls]");
    const status = panel.querySelector("[data-local-status]");
    connections.get(panel)?.abort();
    const subscription = new AbortController();
    connections.set(panel, subscription);
    controls.hidden = false;
    panel.dataset.offlineReady = "";
    const retry = () => {
        if (!panel.isConnected) {
            detach(panel);
            return;
        }
        callback.invokeMethodAsync("SyncAfterReconnectAsync").catch(() => {
            // The durable queue can also be synced manually after sign-in.
        });
    };
    document.getElementById("components-reconnect-modal")?.addEventListener(
        "components-reconnect-state-changed", event => {
            if (event.detail.state === "hide") retry();
        }, { signal: subscription.signal });

    const field = name => controls.querySelector("[data-" + name + "]");
    const timed = tracking === "Hold" || tracking === "Cardio";
    for (const name of ["reps", "weight"]) field(name).parentElement.hidden = timed;
    field("duration").parentElement.hidden = !timed;
    field("distance").parentElement.hidden = tracking !== "Cardio";
    field("queue").addEventListener("click", async () => {
        const button = field("queue");
        button.disabled = true;
        try {
            const inputs = [...controls.querySelectorAll("input")].filter(input => !input.parentElement.hidden);
            if (inputs.some(input => !input.checkValidity())) {
                status.textContent = "Check the set measurements.";
                return;
            }
            const value = name => field(name).parentElement.hidden || field(name).value === "" ? null : field(name).valueAsNumber;
            const reps = value("reps"), weightKg = value("weight"), durationSeconds = value("duration"), distanceMeters = value("distance");
            if ((timed && durationSeconds === null) || (!timed && reps === null) ||
                (tracking === "Strength" && !(weightKg > 0))) {
                status.textContent = "Enter the required set measurements.";
                return;
            }
            const entry = {
                entryId: crypto.randomUUID(), exerciseId, recordedAt: new Date().toISOString(),
                timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone,
                sets: [{ reps, weightKg, durationSeconds, distanceMeters }]
            };
            const iv = crypto.getRandomValues(new Uint8Array(12));
            await navigator.locks.request(databaseName, async () => {
                const currentKey = await transaction("keys", "readonly", store => store.get(account));
                if (!currentKey) throw new Error("Offline storage was disabled.");
                const payload = await crypto.subtle.encrypt({ name: "AES-GCM", iv }, currentKey, new TextEncoder().encode(JSON.stringify(entry)));
                await transaction("entries", "readwrite", store => store.add({ account, entryId: entry.entryId, iv, payload }));
            });
            inputs.forEach(input => { input.value = ""; });
            status.textContent = "Saved on this browser. Pending sync.";
        } catch {
            status.textContent = "The set could not be stored. Your measurements are still in the form.";
        } finally {
            button.disabled = false;
        }
    }, { signal: subscription.signal });

    field("clear").addEventListener("click", async () => {
        if (!window.confirm("Remove local workout logs? Unsynced sets will be lost.")) return;
        try {
            await clearAccount(account);
            controls.hidden = true;
            delete panel.dataset.offlineReady;
            subscription.abort();
            status.textContent = "Offline logging disabled on this browser.";
        } catch {
            status.textContent = "Local logs could not be removed. Try again.";
        }
    }, { signal: subscription.signal });
}

export async function clearAccount(account) {
    if (!account) {
        await forgetPlan();
        return;
    }
    await navigator.locks.request(databaseName, async () => {
        const keys = await transaction("entries", "readonly", store => store.index("account").getAllKeys(account));
        await transaction("entries", "readwrite", store => keys.forEach(key => store.delete(key)));
        const changes = await transaction("changes", "readonly", store => store.index("account").getAllKeys(account));
        await transaction("changes", "readwrite", store => changes.forEach(key => store.delete(key)));
        await forgetPlan(account);
        const plans = await transaction("planWorkouts", "readonly", store => store.index("account").getAllKeys(account));
        await transaction("planWorkouts", "readwrite", store => plans.forEach(key => store.delete(key)));
        await transaction("keys", "readwrite", store => store.delete(account));
    });
}

export async function savePlan(account, plan) {
    if (!navigator.serviceWorker || !navigator.locks || !crypto.subtle)
        throw new Error("Offline plans are unavailable in this browser.");

    const registration = await navigator.serviceWorker.register("./offline-workout-worker.js");
    const worker = registration.installing || registration.waiting;
    if (worker) {
        await new Promise((resolve, reject) => {
            const timeout = setTimeout(() => reject(new Error("Offline page did not install.")), 10000);
            function update() {
                if (worker.state === "activated" || worker.state === "redundant") {
                    clearTimeout(timeout);
                    worker.removeEventListener("statechange", update);
                    if (worker.state === "activated") resolve();
                    else reject(new Error("Offline page did not install."));
                }
            }
            worker.addEventListener("statechange", update);
            update();
        });
    }
    const key = await keyFor(account);
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const payload = await crypto.subtle.encrypt({ name: "AES-GCM", iv }, key,
        new TextEncoder().encode(JSON.stringify({ plan, expiresAt: Date.now() + 86400000 })));
    await navigator.locks.request(databaseName + "-plan", () =>
        transaction("plan", "readwrite", store => store.put({ account, iv, payload }, "current")));
}

export async function readPlan() {
    const saved = await transaction("plan", "readonly", store => store.get("current"));
    if (!saved) return null;
    const key = await transaction("keys", "readonly", store => store.get(saved.account));
    if (!key) return null;
    const clear = await crypto.subtle.decrypt({ name: "AES-GCM", iv: saved.iv }, key, saved.payload);
    const { plan, expiresAt } = JSON.parse(new TextDecoder().decode(clear));
    if (Date.now() > expiresAt) {
        await forgetPlan(saved.account);
        return null;
    }
    return plan;
}

export async function forgetPlan(account) {
    await navigator.locks.request(databaseName + "-plan", async () => {
        const saved = await transaction("plan", "readonly", store => store.get("current"));
        if (saved && (!account || saved.account === account)) {
            await transaction("plan", "readwrite", store => store.delete("current"));
            const history = await transaction("history", "readonly", store => store.get("current"));
            if (history?.account === saved.account)
                await transaction("history", "readwrite", store => store.delete("current"));
        }
    });
}

async function seal(key, value) {
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const payload = await crypto.subtle.encrypt({ name: "AES-GCM", iv }, key,
        new TextEncoder().encode(JSON.stringify(value)));
    return { iv, payload };
}

export async function saveHistory(account, workout) {
    const plan = await transaction("plan", "readonly", store => store.get("current"));
    if (plan?.account !== account || !await readPlan()) return false;
    const key = await transaction("keys", "readonly", store => store.get(account));
    if (!key) return false;
    const sealed = await seal(key, { workout, expiresAt: Date.now() + 86400000 });
    await transaction("history", "readwrite", store => store.put({ account, ...sealed }, "current"));
    return true;
}

export async function readTrustedHistory() {
    if (!await readPlan()) return null;
    const plan = await transaction("plan", "readonly", store => store.get("current"));
    const cached = await transaction("history", "readonly", store => store.get("current"));
    if (!cached || cached.account !== plan?.account) return null;
    const key = await transaction("keys", "readonly", store => store.get(cached.account));
    if (!key) return null;
    const { workout, expiresAt } = await decryptEntry(key, cached);
    if (Date.now() >= expiresAt) return null;
    const pending = await transaction("changes", "readonly", store => store.get([cached.account, workout.id]));
    return { ...workout, pending: Boolean(pending) };
}

export async function queueTrustedHistory(change) {
    return navigator.locks.request(databaseName, async () => {
        const history = await readTrustedHistory();
        const cached = await transaction("history", "readonly", store => store.get("current"));
        if (!history || history.id !== change.sessionId || history.rowVersion !== change.rowVersion || history.pending)
            return false;
        const key = await transaction("keys", "readonly", store => store.get(cached.account));
        const sealed = await seal(key, change);
        await transaction("changes", "readwrite", store => store.add({ account: cached.account, id: change.sessionId, ...sealed }));
        return true;
    });
}

export async function readHistoryChanges(account) {
    const key = await transaction("keys", "readonly", store => store.get(account));
    if (!key) return [];
    const entries = await transaction("changes", "readonly", store => store.index("account").getAll(account));
    return Promise.all(entries.map(entry => decryptEntry(key, entry)));
}

export async function acknowledgeHistory(account, id) {
    await transaction("changes", "readwrite", store => store.delete([account, id]));
    const cached = await transaction("history", "readonly", store => store.get("current"));
    if (cached?.account === account)
        await transaction("history", "readwrite", store => store.delete("current"));
}

async function trustedPlanContext() {
    const saved = await transaction("plan", "readonly", store => store.get("current"));
    if (!saved) throw new Error("No trusted plan is available.");
    const key = await transaction("keys", "readonly", store => store.get(saved.account));
    if (!key) throw new Error("The offline plan was removed.");
    const { plan, expiresAt } = await decryptEntry(key, saved);
    if (Date.now() >= expiresAt) throw new Error("The offline plan expired.");
    return { account: saved.account, key, plan };
}

function validTrainingDay(plan, dayId) {
    const day = plan.days.find(day => day.id === dayId && !day.isRestDay && day.exercises.length > 0);
    if (!day || !plan.assignmentId || !plan.planId || day.exercises.some(exercise => !exercise.id || !exercise.mode))
        throw new Error("Reconnect to refresh the saved training day.");
    return day;
}

async function writePlanWorkout(account, key, draft) {
    const sealed = await seal(key, draft);
    await transaction("planWorkouts", "readwrite", store => store.put({ account, id: draft.sessionId, ...sealed }));
    return draft;
}

export function openPlanWorkout(dayId) {
    return navigator.locks.request(databaseName, async () => {
        const { account, key, plan } = await trustedPlanContext();
        const day = validTrainingDay(plan, dayId);
        const local = new Date();
        const date = [local.getFullYear(), String(local.getMonth() + 1).padStart(2, "0"),
            String(local.getDate()).padStart(2, "0")].join("-");
        if (date < plan.startDate || (plan.endDate && date > plan.endDate))
            throw new Error("This plan is outside its assigned dates.");
        const entries = await transaction("planWorkouts", "readonly", store => store.index("account").getAll(account));
        for (const item of entries) {
            const draft = await decryptEntry(key, item);
            if (draft.assignmentId === plan.assignmentId && draft.planVersion === plan.version && draft.dayId === dayId)
                return draft;
        }
        return writePlanWorkout(account, key, {
            sessionId: crypto.randomUUID(), assignmentId: plan.assignmentId, planId: plan.planId, planVersion: plan.version,
            dayId: day.id, timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone,
            startedAt: local.toISOString(), finishedAt: null, exercises: []
        });
    });
}

async function changePlanWorkout(id, update) {
    return navigator.locks.request(databaseName, async () => {
        const { account, key, plan } = await trustedPlanContext();
        const saved = await transaction("planWorkouts", "readonly", store => store.get([account, id]));
        if (!saved) throw new Error("The offline workout is not available.");
        const draft = await decryptEntry(key, saved);
        if (draft.finishedAt) throw new Error("This workout is already saved for sync.");
        if (draft.assignmentId !== plan.assignmentId || draft.planVersion !== plan.version)
            throw new Error("The cached plan changed. Save the original plan to resume.");
        return writePlanWorkout(account, key, update(draft, validTrainingDay(plan, draft.dayId)));
    });
}

export function addPlanSet(id, planExerciseId, set) {
    return changePlanWorkout(id, (draft, day) => {
        if (!day.exercises.some(exercise => exercise.id === planExerciseId)) throw new Error("Exercise is not in this training day.");
        let exercise = draft.exercises.find(item => item.planExerciseId === planExerciseId);
        if (!exercise) {
            exercise = { planExerciseId, sets: [] };
            draft.exercises.push(exercise);
        }
        if (exercise.sets.length >= 50) throw new Error("This exercise already has 50 sets.");
        exercise.sets.push(set);
        return draft;
    });
}

export function finishPlanWorkout(id) {
    return changePlanWorkout(id, draft => {
        if (draft.exercises.length === 0) throw new Error("Save at least one set before finishing.");
        draft.finishedAt = new Date().toISOString();
        return draft;
    });
}

export async function readFinishedPlanWorkouts(account) {
    const key = await transaction("keys", "readonly", store => store.get(account));
    if (!key) return [];
    const entries = await transaction("planWorkouts", "readonly", store => store.index("account").getAll(account));
    const workouts = await Promise.all(entries.map(item => decryptEntry(key, item)));
    return workouts.filter(workout => workout.finishedAt);
}

export function acknowledgePlanWorkout(account, id) {
    return transaction("planWorkouts", "readwrite", store => store.delete([account, id]));
}
