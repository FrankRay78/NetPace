namespace NetPace.Core;

/// <summary>
/// A no-op implementation of IProgress{T}.
/// </summary>
internal sealed class NullProgress<T> : IProgress<T>
{
    /// <inheritdoc/>
    public void Report(T value) { }
}
