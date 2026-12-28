namespace Modular.Notifications;

public sealed class InboxMessage
{
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TimeToSend = TimeSpan.FromHours(24);

    public Guid Id { get; set; }
    public string MessageType { get; set; }
    public string Payload { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public int FailedAttempts { get; private set; }
    public string? Error { get; private set; }

    internal void Complete(DateTimeOffset now) => ProcessedAt = now;

    internal void Fail(string error, DateTimeOffset now)
    {
        Error = error;
        ProcessedAt = now;
    }

    internal bool TryPostpone(DateTimeOffset now)
    {
        if (now - ReceivedAt >= TimeToSend)
        {
            return false;
        }

        double pause = Math.Min(FirstPause.TotalSeconds * Math.Pow(2, FailedAttempts), LongestPause.TotalSeconds);
        FailedAttempts++;
        NextAttemptAt = now.AddSeconds(pause);

        return true;
    }
}
