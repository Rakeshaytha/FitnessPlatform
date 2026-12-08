using Microsoft.JSInterop;

namespace FitnessPlatform.Web.Components;

internal static class WorkoutHaptics
{
    public static async Task PulseAsync(IJSRuntime js, bool restFinished = false)
    {
        try
        {
            await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./workout.js");
            await module.InvokeVoidAsync("workoutHaptic", restFinished);
        }
        catch (Exception error) when (error is JSException or OperationCanceledException) { }
    }
}
