using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public abstract class DrillBase
{
    public abstract string Name { get; }

    public bool IsRunning { get; protected set; }

    public virtual int BotSlot => -1;

    public abstract void Start();

    public abstract void Stop(string reason);

    public virtual void OnGameFrame()
    {
    }

    public virtual void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
    }

    public virtual void OnTakeDamage(TakeDamageEvent args)
    {
    }

    public virtual void OnModifierEvent(ModifierEvent args)
    {
    }

    public virtual void OnEntitySpawned(CBaseEntity entity)
    {
    }

    public virtual void OnDamageMessage(CCitadelUserMessage_Damage message)
    {
    }

    public virtual void OnBulletHitMessage(CCitadelUserMessage_BulletHit message)
    {
    }
}
