namespace Aurora.Show;

public sealed record ShowContext
{
    public DateTimeOffset Now   { get; init; }
    public AudioSnapshot? Audio { get; init; }
}
