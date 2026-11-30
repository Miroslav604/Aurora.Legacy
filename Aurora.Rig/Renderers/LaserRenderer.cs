namespace Aurora.Rig.Renderers;

/// <summary>
/// Translates <see cref="LaserIntent"/> (two semantic projection banks) into a 34-byte
/// <see cref="LaserPayload"/>. All physical laser output is determined by those bytes.
/// The laser has no dimmer channel — Dimmer is always 0f.
/// </summary>
internal sealed class LaserRenderer : IRigRenderer
{
    private const int ChannelCount = 34;
    private const int BankSize     = 17;

    public FixtureFamily Family => FixtureFamily.Laser;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive || intent.Laser == null)
            return Dark(fixture.Id);

        var laser = intent.Laser;

        // Raw override path: bypasses all semantic translation, copies bytes verbatim.
        // Used for experimentation or when semantic fields don't cover a needed effect.
        // If count is wrong, return dark rather than corrupt DMX output.
        if (laser.RawChannels != null)
        {
            if (laser.RawChannels.Count != ChannelCount)
                return Dark(fixture.Id);

            return Active(fixture.Id, laser.RawChannels);
        }

        // Semantic path: translate LaserIntent fields into 34 DMX bytes
        var bytes = new byte[ChannelCount];

        // Enable byte derivation: CH1 and CH18 must be computed together because CH1 controls
        // both the master output gate AND Bank A participation. The Ehaho L2600 has unusual
        // enable semantics — most fixtures would use separate enable channels per bank.
        //
        // Canonical active value is 128. CH1=255 is the special "disable A, allow B" state.
        // When both banks are off, send CH1=0 to gate the entire laser off at the master level.
        //
        // Truth table:
        //   BankA=on   BankB=on   → CH1=128  CH18=128
        //   BankA=on   BankB=off  → CH1=128  CH18=0
        //   BankA=off  BankB=on   → CH1=255  CH18=128  (CH1=255 gates out A, B still active)
        //   BankA=off  BankB=off  → CH1=0    CH18=0    (master gate off)
        bytes[0]        = DeriveEnableCh1(laser.BankA.Enabled, laser.BankB.Enabled);
        bytes[BankSize] = laser.BankB.Enabled ? (byte)128 : (byte)0;

        WriteBankFields(bytes, 0,        laser.BankA);
        WriteBankFields(bytes, BankSize, laser.BankB);

        return Active(fixture.Id, bytes);
    }

    private static byte DeriveEnableCh1(bool bankAEnabled, bool bankBEnabled)
    {
        if (!bankAEnabled && !bankBEnabled) return 0;
        if (!bankAEnabled && bankBEnabled)  return 255; // CH1=255 gates out Bank A, Bank B active
        return 128;                                     // Bank A active (1–254 range)
    }

    private static void WriteBankFields(byte[] bytes, int offset, LaserProjectionBankIntent bank)
    {
        // offset+0 is the enable byte, already set by the caller using DeriveEnableCh1/CH18 logic.
        if (!bank.Enabled)
        {
            // Offsets 1–16 for a disabled bank are zero — already the default.
            return;
        }

        bytes[offset +  1] = bank.Transform.BoundaryScale;
        bytes[offset +  2] = bank.Pattern.Group;
        bytes[offset +  3] = bank.Pattern.Select;
        bytes[offset +  4] = bank.Transform.Zoom;
        bytes[offset +  5] = bank.Transform.Rotation;
        bytes[offset +  6] = bank.Transform.X;
        bytes[offset +  7] = bank.Transform.Y;
        bytes[offset +  8] = bank.Transform.XDistortion;
        bytes[offset +  9] = bank.Transform.YDistortion;
        bytes[offset + 10] = bank.Color.PaletteRemap;
        bytes[offset + 11] = bank.Color.ColorAnimation;
        bytes[offset + 12] = bank.LineStyle.SampleRendering;
        bytes[offset + 13] = bank.Drawing.HoldDuration;
        bytes[offset + 14] = bank.Drawing.AnimationMode;
        bytes[offset + 15] = bank.Transform.ZoomDepthLimit;
        bytes[offset + 16] = bank.Transform.CyclicGrating;
    }

    private static FixtureFrame Active(Guid id, IReadOnlyList<byte> channels) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = new LaserPayload { Channels = channels } };

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
