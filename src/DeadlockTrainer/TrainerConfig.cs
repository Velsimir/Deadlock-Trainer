namespace DeadlockTrainer;

public sealed class TrainerConfig
{
    public string DataDir { get; set; } = "";
    public string LogDir { get; set; } = "";
    public bool CleanMapOnDrill { get; set; } = true;
    public string StandInHero { get; set; } = "Haze";
    public SavedSpot MidSpot { get; set; } = new() { X = 95.7f, Y = -9.1f, Z = -831.9f, Yaw = -177.7f };
    public AimDrillConfig Aim { get; set; } = new();
    public LaneDrillConfig Lane { get; set; } = new();
    public ParryDrillConfig Parry { get; set; } = new();
    public ComboDrillConfig Combo { get; set; } = new();
}

public sealed class LaneDrillConfig
{
    public int DurationSeconds { get; set; } = 180;
    public int CreepsPerSide { get; set; } = 4;
    public int RespawnDelayMs { get; set; } = 1000;
    public int OrbTimeoutMs { get; set; } = 2600;
    public float SpawnAhead { get; set; } = 300f;
    public float InitialDistance { get; set; } = 800f;
    public float FrontOffset { get; set; } = 220f;
    public float HalfWidth { get; set; } = 300f;
    public float WidthJitter { get; set; } = 40f;
    public float PlayerBack { get; set; } = 600f;
    public float BotBack { get; set; } = 700f;
    public float TowerDistance { get; set; } = 1900f;
    public string BotHero { get; set; } = "Haze";
    public float DeathHealthShare { get; set; } = 0.15f;
    public int DeathPenalty { get; set; } = 3;
    public int[] BotReactionMs { get; set; } = { 900, 550, 300 };
    public float[] BotContestChance { get; set; } = { 0.4f, 0.65f, 0.9f };
    public int[] BotLastHitHealth { get; set; } = { 40, 70, 100 };
    public float[] BotHeroShare { get; set; } = { 0.5f, 0.6f, 0.7f };
    public float[] BotAimError { get; set; } = { 70f, 40f, 15f };
}

public sealed class SpellConfig
{
    public string Hero { get; set; } = "";
    public int Button { get; set; } = 1;
    public string Name { get; set; } = "";
}

public sealed class ParryDrillConfig
{
    public int DurationSeconds { get; set; } = 120;
    public string AttackerHero { get; set; } = "Atlas";
    public float AttackDistance { get; set; } = 105f;
    public int HeavyHoldMs { get; set; } = 650;
    public int ResolveMs { get; set; } = 1500;
    public int StunPauseMs { get; set; } = 3200;
    public int[] AttackMinMs { get; set; } = { 2500, 1500, 900 };
    public int[] AttackMaxMs { get; set; } = { 4500, 4000, 3500 };
    public string HideBy { get; set; } = "transmit";
    public float[] FeintParryChance { get; set; } = { 0.35f, 0.5f, 0.6f };
    public int[] FeintReactionMs { get; set; } = { 260, 180, 110 };
    public string SpellLocation { get; set; } = "yellow";
    public string SpellItem { get; set; } = "upgrade_counterspell";
    public float CircleRadius { get; set; } = 150f;
    public float[] SpellDistance { get; set; } = { 650f, 550f, 450f };
    public int[] SpellTelegraphMs { get; set; } = { 1500, 1000, 600 };
    public int SpellIntervalMs { get; set; } = 2500;
    public int SpellResolveMs { get; set; } = 3000;
    public int MaxCasters { get; set; } = 6;
    public List<SpellConfig> Spells { get; set; } = new()
    {
        new SpellConfig { Hero = "Bebop", Button = 3, Name = "Бибоп: крюк" },
        new SpellConfig { Hero = "Haze", Button = 1, Name = "Пелена: усыпляющий кинжал" },
        new SpellConfig { Hero = "Orion", Button = 1, Name = "Серый Коготь: заряженный выстрел" },
        new SpellConfig { Hero = "Magician", Button = 1, Name = "Синклер: магический снаряд" },
        new SpellConfig { Hero = "Shiv", Button = 1, Name = "Заточка: метательные ножи" },
        new SpellConfig { Hero = "Viscous", Button = 1, Name = "Вискоус: сгусток слизи" },
        new SpellConfig { Hero = "Lash", Button = 3, Name = "Лэш: удар плетью" },
        new SpellConfig { Hero = "Hornet", Button = 3, Name = "Виндикта: ворон" },
    };
}

public sealed class ComboDrillConfig
{
    public int DurationSeconds { get; set; } = 180;
    public int GapMs { get; set; } = 2000;
    public float BotDistance { get; set; } = 260f;
    public int MaxUpgradeBits { get; set; } = 15;
    public Dictionary<string, string> Sequences { get; set; } = new();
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
    public bool ZoneOnLanes { get; set; } = false;
    public float ZoneRadius { get; set; } = 150f;
    public float ZoneSpeed { get; set; } = 0f;
    public float ZoneSpeedFactor { get; set; } = 0.667f;
    public int ZoneHitGraceMs { get; set; } = 300;

    public int ReturnSeconds { get; set; } = 5;
    public float ReturnMargin { get; set; } = 20f;
    public float FadeSeconds { get; set; } = 0.25f;
    public float OverviewDistanceFactor { get; set; } = 2f;
    public float OverviewPitch { get; set; } = 70f;

    public float StaminaRefill { get; set; } = 3f;
    public bool InfiniteAmmo { get; set; } = true;
}
