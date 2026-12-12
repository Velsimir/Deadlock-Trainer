namespace DeadlockTrainer;

public sealed class TrainerConfig
{
    public string DataDir { get; set; } = @"C:\Projects\DeadlockTrainer\data";
    public string LogDir { get; set; } = @"C:\Projects\DeadlockTrainer\logs";
    public bool CleanMapOnDrill { get; set; } = true;
    public SavedSpot MidSpot { get; set; } = new() { X = 95.7f, Y = -9.1f, Z = -831.9f, Yaw = -177.7f };
    public AimDrillConfig Aim { get; set; } = new();
}

public sealed class AimDrillConfig
{
    public int DurationSeconds { get; set; } = 60;
    public int CountdownSeconds { get; set; } = 3;
    public int ResultSeconds { get; set; } = 10;

    public float ArenaX { get; set; } = 0f;
    public float ArenaY { get; set; } = 0f;
    public float ArenaZ { get; set; } = -832f;
    public float ArenaRadius { get; set; } = 540f;
    public float MinPlayerDistance { get; set; } = 220f;

    public int SegmentMinMs { get; set; } = 350;
    public int SegmentMaxMs { get; set; } = 900;
    public int TravelMaxMs { get; set; } = 2600;
    public float TravelChance { get; set; } = 0.5f;

    public float JumpChance { get; set; } = 0.35f;
    public float AirDashChance { get; set; } = 0.6f;
    public float WallJumpChance { get; set; } = 0.25f;
    public float DashSlideChance { get; set; } = 0.2f;
    public int DashJumpDelayMs { get; set; } = 480;

    public float LaneRadius { get; set; } = 700f;
    public float HighLevelChance { get; set; } = 0.35f;
    public bool BorderEnabled { get; set; } = true;
    public bool ZoneEnabled { get; set; } = true;
    public float ZoneRadius { get; set; } = 150f;
    public float ZoneSpeed { get; set; } = 0f;
    public float ZoneSpeedFactor { get; set; } = 0.667f;
    public int ZoneHitGraceMs { get; set; } = 300;

    public int ReturnSeconds { get; set; } = 5;
    public float ReturnMargin { get; set; } = 20f;
    public float FadeSeconds { get; set; } = 0.25f;
    public float OverviewDistanceFactor { get; set; } = 1.7f;
    public float OverviewPitch { get; set; } = 55f;

    public float StaminaRefill { get; set; } = 3f;
    public bool InfiniteAmmo { get; set; } = true;
}
