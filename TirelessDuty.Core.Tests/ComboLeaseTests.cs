namespace TirelessDuty.Core.Tests;

public class ComboLeaseTests
{
    private readonly FakeCombo combo = new();
    private readonly ComboLease lease;

    public ComboLeaseTests() => this.lease = new(this.combo);

    [Fact]
    public void SwitchesOnBeforeTheOptions()
    {
        Assert.True(this.lease.Start(4));
        Assert.Equal("state True", this.combo.Calls[1]);
        Assert.Contains("option 1 4", this.combo.Calls);
        Assert.Contains("option 2 2", this.combo.Calls);
        Assert.Contains("option 0 True", this.combo.Calls);
        Assert.True(this.combo.IsOn);
    }

    [Fact]
    public void WrathComboFailsWhenTheOptionsComeFirst()
    {
        // Tireless Duty 0.3.0.0 set the options first, and Wrath Combo then never switched on.
        var id = this.combo.Register()!.Value;
        this.combo.SetOption(id, 0, true);
        Assert.Throws<KeyNotFoundException>(() => this.combo.SetState(id, true));
    }

    [Fact]
    public void GetsControlBackAfterAChangeOfTheJob()
    {
        this.lease.Start(4);
        this.combo.ChangeJob();
        Assert.False(this.combo.IsOn);
        this.lease.Keep();
        Assert.True(this.combo.IsOn);
        Assert.True(this.lease.IsHeld);
        Assert.Equal(2, this.combo.Calls.Count(x => x == "option 1 4"));
    }

    [Fact]
    public void StaysOffDuringAPauseEvenAfterAChangeOfTheJob()
    {
        this.lease.Start(4);
        this.lease.Set(false);
        Assert.False(this.combo.IsOn);
        this.combo.ChangeJob();
        this.lease.Keep();
        Assert.True(this.lease.IsHeld);
        Assert.False(this.combo.IsOn);
        this.lease.Set(true);
        Assert.True(this.combo.IsOn);
    }

    [Fact]
    public void ADeadLeaseIsNotUsedForTheNextDuty()
    {
        this.lease.Start(4);
        this.combo.ChangeJob();
        Assert.True(this.lease.Start(6));
        Assert.True(this.combo.IsOn);
        Assert.Contains("option 1 6", this.combo.Calls);
    }

    [Fact]
    public void LeavesItAloneWhenThePlayerTookControlAway()
    {
        this.lease.Start(4);
        this.combo.IsBlocked = true;
        var before = this.combo.Calls.Count(x => x == "register");
        this.lease.Keep();
        this.lease.Keep();
        Assert.Equal(before, this.combo.Calls.Count(x => x == "register"));
        Assert.False(this.combo.IsOn);
    }

    [Fact]
    public void AsksAgainWhenItWasNotReadyYet()
    {
        this.combo.IsMissing = true;
        Assert.False(this.lease.Start(4));
        for (var i = 0; i < 20; i++)
            this.lease.Keep();
        this.combo.IsMissing = false;
        this.lease.Keep();
        Assert.True(this.lease.IsHeld);
        Assert.True(this.combo.IsOn);
    }

    [Fact]
    public void StopsAskingWhoeverRefuses()
    {
        this.combo.IsBlocked = true;
        this.lease.Start(4);
        for (var i = 0; i < 20; i++)
            this.lease.Keep();
        Assert.Equal(5, this.combo.Calls.Count(x => x == "register"));
        this.lease.Stop();
        this.combo.IsBlocked = false;
        this.lease.Keep();
        Assert.False(this.lease.IsHeld);
    }

    [Fact]
    public void SaysWhenItIsRefused()
    {
        this.combo.IsBlocked = true;
        Assert.False(this.lease.Start(4));
        Assert.False(this.lease.IsHeld);
        this.combo.IsBlocked = false;
        this.combo.IsMissing = true;
        Assert.False(this.lease.Start(4));
        this.lease.Keep();
        Assert.False(this.lease.IsHeld);
    }

    [Fact]
    public void GivesControlBack()
    {
        this.lease.Start(4);
        this.lease.Stop();
        Assert.Contains("release", this.combo.Calls);
        Assert.False(this.lease.IsHeld);
        var calls = this.combo.Calls.Count;
        this.lease.Keep();
        this.lease.Stop();
        Assert.Equal(calls, this.combo.Calls.Count);
    }

    /// <summary>Behaves like Wrath Combo 1.0.4.29, with its fault.</summary>
    private sealed class FakeCombo : IComboCalls
    {
        private Guid? current;
        private bool? state;
        private int options;

        public List<string> Calls { get; } = [];

        public bool IsMissing { get; set; }

        public bool IsBlocked { get; set; }

        public bool IsOn => !this.IsBlocked && this.current is not null && this.state == true;

        public void ChangeJob() => this.current = null;

        public bool IsReady() => !this.IsMissing;

        public Guid? Register()
        {
            this.Calls.Add("register");
            if (this.IsBlocked)
                return null;
            (this.current, this.state, this.options) = (Guid.NewGuid(), null, 0);
            return this.current;
        }

        public int SetState(Guid lease, bool on)
        {
            this.Calls.Add($"state {on}");
            if (this.Refuse(lease) is { } answer)
                return answer;
            if (this.options > 0 && this.state is null)
                throw new KeyNotFoundException();
            if (this.options > 0 && this.state == on)
                return 13;
            this.state = on;
            return 0;
        }

        public int SetJobReady(Guid lease)
        {
            this.Calls.Add("job");
            return this.Refuse(lease) ?? 1;
        }

        public int SetOption(Guid lease, int option, object value)
        {
            this.Calls.Add($"option {option} {value}");
            if (this.Refuse(lease) is { } answer)
                return answer;
            this.options++;
            return 0;
        }

        public void Release(Guid lease)
        {
            this.Calls.Add("release");
            this.current = null;
        }

        private int? Refuse(Guid lease) => this.IsBlocked ? 12 : lease != this.current ? ComboLease.InvalidLease : null;
    }
}
