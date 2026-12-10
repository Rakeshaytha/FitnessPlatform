import { changeTrustedDraft, forgetPlan, queueTrustedHistory, readPlan, readTrustedDrafts, readTrustedHistory } from "./offline-exercise-log.js";

const root = document.querySelector("#plan");
const status = document.querySelector("#status");
const remove = document.querySelector("#remove");
const drafts = document.querySelector("#drafts");
const history = document.querySelector("#history");
function add(parent, tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    parent.append(node);
    return node;
}

const fields = [
    ["reps", "Reps", 1, 10000, "1"],
    ["weightKg", "Weight (kg)", 0.001, 2000, ".001"],
    ["durationSeconds", "Duration (seconds)", 1, 86400, "1"],
    ["distanceMeters", "Distance (metres)", 0, 500000, ".01"]
];

try {
    const plan = await readPlan();
    if (!plan) {
        status.textContent = "No saved plan. Reconnect and save a plan on this browser.";
    } else {
        status.textContent = "Saved plan available offline.";
        add(root, "h2", plan.name);
        for (const day of plan.days) {
            const card = add(root, "article", "");
            add(card, "h3", "Day " + day.number + " · " + day.name);
            if (day.isRestDay) add(card, "p", "Rest day");
            else for (const exercise of day.exercises) {
                const target = exercise.durationSeconds == null ? exercise.reps + " reps" : exercise.durationSeconds + " seconds";
                add(card, "p", exercise.name + " · " + exercise.sets + " sets · " + target);
            }
        }
        remove.hidden = false;
        await renderDrafts();
        await renderHistory();
    }
} catch {
    status.textContent = "The saved plan could not be opened. Reconnect to refresh it.";
}

remove.addEventListener("click", async () => {
    try {
        await forgetPlan();
        root.replaceChildren();
        drafts.replaceChildren();
        history.replaceChildren();
        remove.hidden = true;
        status.textContent = "Saved plan removed.";
    } catch {
        status.textContent = "The saved plan could not be removed. Try again.";
    }
});

async function renderDrafts() {
    const entries = await readTrustedDrafts();
    drafts.replaceChildren();
    if (entries.length === 0) return;
    add(drafts, "h2", "Pending exercise logs");
    for (const draft of entries) {
        const card = add(drafts, "article", "");
        add(card, "h3", new Date(draft.entry.recordedAt).toLocaleString());
        if (draft.attempted) {
            add(card, "p", "An upload was attempted. Reconnect to sync before changing this entry.");
            continue;
        }
        const form = add(card, "form", "");
        const readSets = draft.entry.sets.map((set, index) => {
            const group = add(form, "fieldset", "");
            add(group, "legend", "Set " + (index + 1));
            const editable = fields.filter(([key]) => set[key] != null).map(([key, label, min, max, step]) => {
                const wrapper = add(group, "label", label + " ");
                const input = add(wrapper, "input", "");
                Object.assign(input, { type: "number", min, max, step, required: true, value: set[key] });
                return [key, input];
            });
            return () => ({ ...set, ...Object.fromEntries(editable.map(([key, input]) => [key, input.valueAsNumber])) });
        });
        const save = add(form, "button", "Save corrections");
        const remove = add(form, "button", "Delete queued log");
        remove.type = "button";
        const result = add(form, "p", "");
        result.setAttribute("role", "status");
        async function update(replacement) {
            save.disabled = remove.disabled = true;
            try {
                if (await changeTrustedDraft(draft, replacement)) {
                    await renderDrafts();
                    status.textContent = replacement === null ? "Queued log deleted." : "Corrections saved on this browser.";
                } else result.textContent = "This log changed or was submitted. Reopen the page to refresh the queue.";
            } catch {
                result.textContent = "The change could not be saved. The prior entry is still queued.";
            } finally {
                save.disabled = remove.disabled = false;
            }
        }
        form.addEventListener("submit", event => {
            event.preventDefault();
            void update(readSets.map(read => read()));
        });
        remove.addEventListener("click", () => {
            if (window.confirm("Remove this unsynced exercise log from the browser?")) void update(null);
        });
    }
}

async function renderHistory() {
    const workout = await readTrustedHistory();
    history.replaceChildren();
    if (!workout) return;
    add(history, "h2", "Saved workout");
    const card = add(history, "article", "");
    add(card, "h3", workout.name);
    if (workout.pending) {
        add(card, "p", "Workout change pending sync.");
        return;
    }
    const feedback = add(card, "p", "");
    feedback.setAttribute("role", "status");
    async function queue(change) {
        try {
            if (await queueTrustedHistory({ sessionId: workout.id, rowVersion: workout.rowVersion, ...change }))
                await renderHistory();
            else feedback.textContent = "The saved workout changed. Refresh it when connected.";
        } catch {
            feedback.textContent = "The workout change could not be stored. Try again.";
        }
    }
    for (const exercise of workout.exercises) {
        add(card, "h4", exercise.name);
        for (const set of exercise.sets) {
            const form = add(card, "form", "");
            const label = add(form, "label", "Set " + set.number + " duration (seconds) ");
            const input = add(label, "input", "");
            Object.assign(input, { type: "number", min: 1, max: 86400, step: 1, required: true, value: set.duration ?? "" });
            add(form, "button", "Queue duration correction");
            form.addEventListener("submit", event => {
                event.preventDefault();
                void queue({ exerciseId: exercise.id, setId: set.id, durationSeconds: input.valueAsNumber });
            });
        }
    }
    if (workout.canDelete) {
        const button = add(card, "button", "Queue workout deletion");
        button.addEventListener("click", () => {
            if (window.confirm("Delete this manual workout after reconnecting?")) void queue({});
        });
    }
}
