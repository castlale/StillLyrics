using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;

namespace StillLyrics
{
    internal static class WindowsOperation
    {
        internal static async Task<T> Complete<T>(IAsyncOperation<T> operation, CancellationToken token)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = (op, status) =>
            {
                try { result.TrySetResult(op.GetResults()); }
                catch (Exception ex) { result.TrySetException(ex); }
            };
            using (token.Register(() => { if (result.TrySetCanceled()) operation.Cancel(); }))
                return await result.Task.ConfigureAwait(false);
        }
    }
}
