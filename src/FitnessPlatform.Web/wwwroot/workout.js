export function timeZone() { return Intl.DateTimeFormat().resolvedOptions().timeZone; }

export function workoutHaptic(restFinished) {
    if (typeof navigator.vibrate === "function") navigator.vibrate(restFinished ? [35, 105, 35] : 30);
}
