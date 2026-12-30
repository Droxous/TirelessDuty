using TirelessDuty.Core;

namespace TirelessDuty.Chores;

/// <summary>Something to do outside of duties. A finally block in its steps has to leave the game in a sensible state.</summary>
internal abstract class Chore
{
    public abstract string Title { get; }

    /// <summary>For the settings: what it does and where.</summary>
    public abstract string Description { get; }

    /// <summary>What is going on.</summary>
    public string Status { get; protected set; } = "";

    /// <summary>Why it can't be done at all, for example because something isn't unlocked or installed. Null when it can.</summary>
    public virtual string? FindProblem() => null;

    /// <summary>Whether the player is logged out for a while.</summary>
    public virtual bool ChangesCharacter => false;

    /// <summary>Whether it can be done in the queue for a duty, and stopped at any moment.</summary>
    public virtual bool WorksInQueue => false;

    /// <summary>Whether there is anything to do. Asked again right before it starts.</summary>
    public abstract bool IsNeeded();

    public abstract IEnumerable<Step> Run();
}
