namespace TirelessDuty.Core;

/// <summary>The calls of Tireless Combat and Wrath Combo. Both take the same numbers.</summary>
public interface IComboCalls
{
    bool IsReady();

    Guid? Register();

    int SetState(Guid lease, bool on);

    int SetJobReady(Guid lease);

    int SetOption(Guid lease, int option, object value);

    void Release(Guid lease);
}

/// <summary>Has control over the plugin that fights, and gets it back when it is lost, for example after a change of the job.</summary>
public sealed class ComboLease(IComboCalls calls)
{
    /// <summary>The answer when the lease doesn't exist any more.</summary>
    public const int InvalidLease = 11;

    private const int InCombatOnly = 0;
    private const int Targets = 1;
    private const int Healing = 2;
    private const int AutoRez = 9;
    private const int AutoCleanse = 11;
    private const int IncludeNpcs = 12;

    /// <summary>Whoever has the least health now.</summary>
    private const int LowestCurrentHealth = 2;

    /// <summary>Whoever still refuses after this many tries means it.</summary>
    private const int MostRefusals = 5;

    private Guid? lease;
    private int triesLeft;
    private bool isOn;
    private int targets;

    public bool IsHeld => this.lease is not null;

    /// <summary>False when it doesn't give away control.</summary>
    public bool Start(int targets)
    {
        this.targets = targets;
        this.isOn = true;
        this.triesLeft = MostRefusals;
        return this.Begin();
    }

    private bool Begin()
    {
        if (!calls.IsReady())
            return false;
        // A lease that is left over may be dead.
        if (this.lease is { } old && calls.SetState(old, true) == InvalidLease)
            this.lease = null;
        this.lease ??= calls.Register();
        if (this.lease is not { } id)
        {
            this.triesLeft--;
            return false;
        }

        // Once it was given away, only the player takes it back.
        this.triesLeft = 0;
        // The state comes first: Wrath Combo fails when there are options but no state yet.
        calls.SetState(id, true);
        calls.SetJobReady(id);
        // It never starts a fight by itself: whoever leads does.
        foreach (var option in (int[])[InCombatOnly, AutoRez, AutoCleanse, IncludeNpcs])
            calls.SetOption(id, option, true);
        calls.SetOption(id, Healing, LowestCurrentHealth);
        calls.SetOption(id, Targets, this.targets);
        return true;
    }

    public void Set(bool on)
    {
        this.isOn = on;
        this.Keep();
    }

    /// <summary>To be called now and then. If the player took control away, it stays with the player.</summary>
    public void Keep()
    {
        if (this.lease is { } id)
        {
            if (calls.SetState(id, this.isOn) != InvalidLease)
                return;
            this.lease = null;
            this.triesLeft = 1;
        }

        // The other plugin may still have been starting when it was asked first.
        if (this.triesLeft > 0 && this.Begin() && !this.isOn && this.lease is { } begun)
            calls.SetState(begun, false);
    }

    public void Stop()
    {
        if (this.lease is { } id)
            calls.Release(id);
        this.lease = null;
        this.triesLeft = 0;
        this.isOn = false;
    }
}
