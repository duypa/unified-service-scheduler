namespace UnifiedServiceScheduler.Application.Storage;

/// <summary>A database failure that the booking rules know how to handle.</summary>
public sealed class StorageException(StorageFailure failure, Exception innerException)
    : Exception($"Storage failure: {failure}.", innerException)
{
    public StorageFailure Failure { get; } = failure;
}
