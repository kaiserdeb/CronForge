using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CronForge.Abstractions.Messaging;

namespace CronForge.Core.Messaging;

public sealed class ChannelJobMessageBus : IJobMessageChannel
{
    private readonly Channel<JobMessage> _channel = Channel.CreateUnbounded<JobMessage>(
        new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    public async ValueTask PublishAsync(JobMessage message, CancellationToken ct = default)
    {
        await _channel.Writer.WriteAsync(message, ct);
    }

    public async IAsyncEnumerable<JobMessage> ConsumeAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var message in _channel.Reader.ReadAllAsync(ct))
        {
            yield return message;
        }
    }

    public ValueTask CompleteAsync(JobMessage message, CancellationToken ct = default) => ValueTask.CompletedTask;

    public ValueTask AbandonAsync(JobMessage message, string? reason = null, CancellationToken ct = default) => ValueTask.CompletedTask;
}
