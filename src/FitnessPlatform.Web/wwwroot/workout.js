export function timeZone() { return Intl.DateTimeFormat().resolvedOptions().timeZone; }

export function workoutHaptic(restFinished) {
    if (typeof navigator.vibrate === "function") navigator.vibrate(restFinished ? [35, 105, 35] : 30);
}

export function getWorkoutScroll() { return window.scrollY; }
export function setWorkoutScroll(top) { window.scrollTo({ top, behavior: "instant" }); }
