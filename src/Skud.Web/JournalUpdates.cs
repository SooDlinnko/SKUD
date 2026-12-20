using Microsoft.AspNetCore.Http.Features;

namespace Skud.Web;

public sealed class JournalUpdates
{
    private TaskCompletionSource _signal = NewSignal();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Publish() => Interlocked.Exchange(ref _signal, NewSignal()).TrySetResult();

    public async Task StreamAsync(HttpContext context)
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var cancellationToken = context.RequestAborted;
        var pending = Volatile.Read(ref _signal).Task;

        await context.Response.WriteAsync(": connected\n\n", cancellationToken);
        await context.Response.Body.FlushAsync(cancellationToken);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await pending.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
                pending = Volatile.Read(ref _signal).Task;
                await context.Response.WriteAsync("data: changed\n\n", cancellationToken);
            }
            catch (TimeoutException)
            {
                await context.Response.WriteAsync(": keep-alive\n\n", cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            await context.Response.Body.FlushAsync(cancellationToken);
        }
    }
}
