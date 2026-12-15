namespace NetPace.Core.Settings;

/// <summary>
/// Settings for the upload speed test.
/// </summary>
public sealed record UploadTestSettings
{
    /// <summary>
    /// The size step in kilobytes used to grow the payload size per increment.
    /// </summary>
    /// <remarks>
    /// This value defines how much larger each successive payload is compared to the previous one.
    /// </remarks>
    public int UploadSizeIncrementKb { get; init; } = 200;

    /// <summary>
    /// The number of incremental upload sizes to generate for the test.
    /// </summary>
    /// <remarks>
    /// Each increment increases the payload size by <see cref="UploadSizeIncrementKb"/>. For example, if set to 6 and
    /// <c>BaseSizeKb</c> is 200, it generates sizes of 200KB, 400KB, ..., up to 1.2MB.
    /// </remarks>
    public int UploadIncrements { get; init; } = 6;

    /// <summary>
    /// The number of times to repeat the upload for each size.
    /// </summary>
    /// <remarks>
    /// Repeated payloads simulate uploading multiple chunks of the same size and improve sample accuracy.
    /// </remarks>
    public int UploadSizeIterations { get; init; } = 10;

    /// <summary>
    /// The number of parallel tasks used to upload test data concurrently. It must be at least 1:
    /// an upload test run with fewer throws <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    public int UploadParallelTasks { get; init; } = 8;

    /// <summary>
    /// Total-byte budget cap for the upload phase, in IEC MiB. Once the bytes sent by the uploads
    /// that completed successfully reach this value, the phase is cancelled: in-flight uploads are
    /// cancelled rather than awaited, and no further uploads are scheduled. What those in-flight
    /// uploads had already sent still counts towards the reported figure, so actual bytes
    /// processed may exceed the cap, by more the more parallel the phase is.
    /// </summary>
    /// <remarks>
    /// Distinct from the per-request size, which is derived from
    /// <see cref="UploadSizeIncrementKb"/> × <see cref="UploadIncrements"/>.
    /// The default <see cref="int.MaxValue"/> sentinel means "no cap".
    /// <para>
    /// On every profile but <see cref="Profile.Mega"/> the scheduled requests sum to less than
    /// this cap, so what ends the phase is the request list running out rather than the budget
    /// binding. A profile's figure is therefore a ceiling on what it may move, not an estimate of
    /// what it does.
    /// </para>
    /// </remarks>
    public int UploadSizeMb { get; init; } = int.MaxValue;
}
