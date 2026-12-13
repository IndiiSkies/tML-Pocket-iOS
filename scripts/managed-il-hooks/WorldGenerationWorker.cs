namespace PocketRuntime;

public static partial class ManagedILHooks
{
    // Interpreter dispatch adds managed frames to recursive terrain passes. Keep
    // generation off the platform thread pool's small default worker stack.
    public static Task StartWorldGeneration(TaskFactory factory, Action<object?> callback, object? state)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(callback);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => {
            try { callback(state); completion.SetResult(); }
            catch (Exception error) { completion.SetException(error); }
        }, 16 * 1024 * 1024) { IsBackground = true, Name = "Pocket world generation" };
        worker.Start();
        return completion.Task;
    }
}
