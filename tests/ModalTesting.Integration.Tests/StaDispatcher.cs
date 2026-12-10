using System.Windows.Threading;

namespace ModalTesting.Integration.Tests;

// A test owns its entire STA lifetime, including WPF dispatcher teardown.
internal static class StaDispatcher
{
    internal static async Task RunAsync(Func<Task> action, TimeSpan timeout)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                dispatcher.BeginInvoke(new Action(async () =>
                {
                    try { await action(); }
                    catch (Exception e) { failure = e; }
                    finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
                }));
                Dispatcher.Run();
            }
            catch (Exception e) { failure ??= e; }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(null);
                if (failure is null) completion.TrySetResult();
                else completion.TrySetException(failure);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.IsBackground = true; thread.Start();
        try { await completion.Task.WaitAsync(timeout); }
        finally
        {
            if (completion.Task.IsCompleted && !thread.Join(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("The UI test dispatcher stopped but its STA thread did not exit.");
        }
    }
}
