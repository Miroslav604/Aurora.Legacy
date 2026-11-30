namespace Aurora.Audio.Internal;

/// <summary>
/// Single-slot store for the latest <see cref="AudioSnapshot"/>.
/// </summary>
/// <remarks>
/// Written by the capture thread and read by UI/show threads.
/// Volatile read/write provides the required visibility guarantee without a lock —
/// reference assignment is atomic on all .NET-supported platforms.
/// </remarks>
internal sealed class AudioSnapshotStore
{
    private AudioSnapshot? _latest;

    /// <summary>The most recently written snapshot, or <c>null</c> before the first frame.</summary>
    public AudioSnapshot? Latest => Volatile.Read(ref _latest);

    /// <summary>Replace the stored snapshot. Called once per hop on the capture thread.</summary>
    public void Write(AudioSnapshot snapshot) => Volatile.Write(ref _latest, snapshot);
}
