using System.Windows.Threading;

namespace ModalTesting.Integration.Tests;

public sealed partial class SignalWorkflowTests
{
    [Fact]
    public async Task UiTestCompletionWaitsForDispatcherAndThreadShutdown()
    {
        using var release = new ManualResetEventSlim();
        var shutdownStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread? uiThread = null;
        var run = OnDispatcher(() =>
        {
            uiThread = Thread.CurrentThread;
            Dispatcher.CurrentDispatcher.ShutdownStarted += (_, _) =>
            {
                shutdownStarted.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test did not release dispatcher shutdown.");
            };
            return Task.CompletedTask;
        });
        bool completedBeforeShutdown;
        try
        {
            await shutdownStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            // Allow the completion continuation to run while dispatcher shutdown is deliberately held.
            await Task.WhenAny(run, Task.Delay(100));
            completedBeforeShutdown = run.IsCompleted;
        }
        finally { release.Set(); }
        await run;
        Assert.False(completedBeforeShutdown, "The UI test completed before its dispatcher finished shutting down.");
        Assert.False(uiThread!.IsAlive, "The UI test left its STA thread running.");
    }
}
