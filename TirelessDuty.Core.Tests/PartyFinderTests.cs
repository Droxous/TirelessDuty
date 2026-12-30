namespace TirelessDuty.Core.Tests;

public class PartyFinderTests
{
    private const uint Warrior = 21;
    private const uint Paladin = 19;
    private const uint Sage = 40;
    private const uint Dragoon = 22;
    private const uint Bard = 23;

    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly PartySeeker Seeker = new(Warrior, 700);
    private static readonly PartyWish Wish = new() { Duty = 7 };

    private static readonly PartyListing Party = new(1, 7)
    {
        Comment = "Farm, know the fight",
        Slots = 4,
        Filled = 2,
        Seats = [new PartySeat([Sage], Sage), new PartySeat([Warrior, Paladin], 0), new PartySeat([Dragoon], Dragoon), new PartySeat([Bard], 0)],
    };

    private static string? Check(PartyListing party, PartyWish? wish = null, PartySeeker? seeker = null) => PartyMatch.FindProblem(party, wish ?? Wish, seeker ?? Seeker);

    [Fact]
    public void TakesWhatFits() => Assert.Null(Check(Party));

    [Fact]
    public void SaysWhatIsWrong()
    {
        Assert.Contains("another duty", Check(Party with { Duty = 8 }));
        Assert.Contains("another duty", Check(Party with { Duty = 0 }, new PartyWish()));
        Assert.Contains("your own", Check(Party with { IsOwn = true }));
        Assert.Contains("full", Check(Party with { Filled = 4 }));
        Assert.Contains("password", Check(Party with { HasPassword = true }));
        Assert.Null(Check(Party with { HasPassword = true }, Wish with { WithoutPassword = false }));
        Assert.Contains("2 of 4 are there", Check(Party, Wish with { LeastFilled = 3 }));
        Assert.Contains("2 of 4 slots", Check(Party, Wish with { LeastFree = 3 }));
        Assert.Contains("isn't unrestricted", Check(Party, Wish with { Sync = PartySync.Unrestricted }));
        Assert.Contains("is unrestricted", Check(Party with { IsUnrestricted = true }, Wish with { Sync = PartySync.Restricted }));
        Assert.Null(Check(Party with { IsUnrestricted = true }));
        Assert.Contains("loot", Check(Party with { Loot = PartyLoot.Lootmaster }, Wish with { Loot = PartyLoot.Normal }));
        Assert.Null(Check(Party with { Loot = PartyLoot.Lootmaster }));
    }

    [Fact]
    public void AnUnknownLanguageIsNoReason()
    {
        var wish = Wish with { Languages = PartyLanguages.English | PartyLanguages.German };
        Assert.Null(Check(Party, wish));
        Assert.Null(Check(Party with { Languages = PartyLanguages.German | PartyLanguages.French }, wish));
        Assert.Contains("languages", Check(Party with { Languages = PartyLanguages.French }, wish));
        Assert.Null(Check(Party with { Languages = PartyLanguages.French }));
    }

    [Fact]
    public void LooksAtTheItemLevel()
    {
        Assert.Contains("Yours is 700", Check(Party with { ItemLevel = 710 }));
        Assert.Null(Check(Party with { ItemLevel = 700 }));
        Assert.Contains("asks for item level 700", Check(Party with { ItemLevel = 700 }, Wish with { HighestItemLevel = 690 }));
        Assert.Contains("only asks for", Check(Party with { ItemLevel = 600 }, Wish with { LowestItemLevel = 690 }));
        Assert.Contains("doesn't ask", Check(Party, Wish with { LowestItemLevel = 690 }));
        Assert.Null(Check(Party with { ItemLevel = 695 }, Wish with { LowestItemLevel = 690, HighestItemLevel = 700 }));
    }

    [Fact]
    public void LooksForWords()
    {
        Assert.Null(Check(Party, Wish with { Words = "farm, FIGHT,", BadWords = "learn" }));
        Assert.Contains("\"clear\" isn't", Check(Party, Wish with { Words = "farm, clear" }));
        Assert.Contains("\"farm\" is in", Check(Party, Wish with { BadWords = "learn, farm" }));
        Assert.Null(Check(Party, Wish with { Words = " , ", BadWords = "," }));
    }

    [Fact]
    public void LooksForASlot()
    {
        var gunbreaker = new PartySeeker(37, 700);
        Assert.Contains("your job", Check(Party, seeker: gunbreaker));
        Assert.Null(Check(Party, Wish with { Seat = SeatWish.MyRole }, gunbreaker));
        // The healer's slot is taken.
        Assert.Contains("your role", Check(Party, Wish with { Seat = SeatWish.MyRole }, new PartySeeker(Sage, 700)));
        Assert.Null(Check(Party, Wish with { Seat = SeatWish.Any }, new PartySeeker(Sage, 700)));
        // Someone who gathers has no role.
        Assert.Contains("your role", Check(Party, Wish with { Seat = SeatWish.MyRole }, new PartySeeker(16, 700)));
    }

    [Fact]
    public void EachJobOnlyOnce()
    {
        var party = Party with { EachJobOnce = true, Seats = [new PartySeat([Warrior], Warrior), new PartySeat([Warrior, Paladin], 0)], Slots = 2, Filled = 1 };
        Assert.Contains("only once", Check(party));
        Assert.Null(Check(party with { EachJobOnce = false }));
        Assert.Null(Check(party, seeker: new PartySeeker(Paladin, 700)));
    }

    [Fact]
    public void AnAllianceDoesntTellAllSlots() => Assert.Null(Check(Party with { Slots = 24, Filled = 10 }, seeker: new PartySeeker(Sage, 700)));

    [Fact]
    public void TheFullestComesFirst()
    {
        PartyListing[] parties =
        [
            Party with { Id = 1, Filled = 1, EndsAt = Now.AddMinutes(60) },
            Party with { Id = 2, Filled = 3, EndsAt = Now.AddMinutes(10) },
            Party with { Id = 3, Filled = 3, EndsAt = Now.AddMinutes(20) },
        ];
        Assert.Equal([3ul, 2, 1], PartyMatch.Sort(parties).Select(x => x.Id));
    }

    [Fact]
    public void TheListIsCompleteAfterAPause()
    {
        var board = new PartyBoard();
        Assert.False(board.Settle(Now));
        board.Ask(Now);
        board.Receive(Party, Now.AddSeconds(1));
        board.Receive(Party with { Id = 2 }, Now.AddSeconds(2));
        Assert.False(board.Settle(Now.AddSeconds(3)));
        Assert.Empty(board.Parties);
        Assert.True(board.Settle(Now.AddSeconds(3.5)));
        Assert.Equal(2, board.Parties.Count);
        Assert.False(board.Settle(Now.AddSeconds(60)));

        // No answer means that there are none left.
        board.Ask(Now.AddSeconds(60));
        Assert.False(board.Settle(Now.AddSeconds(67)));
        Assert.Equal(2, board.Parties.Count);
        Assert.True(board.Settle(Now.AddSeconds(68)));
        Assert.Empty(board.Parties);
    }

    [Fact]
    public void TellsAboutAPartyOnce()
    {
        var board = new PartyBoard();
        Assert.Equal([1ul], Look(board, 0, Party));
        Assert.Empty(Look(board, 1, Party));
        Assert.Equal([2ul], Look(board, 2, Party, Party with { Id = 2 }));
        // It was only missing in one list.
        Assert.Empty(Look(board, 3, Party));
        Assert.Empty(Look(board, 4, Party, Party with { Id = 2 }));
        // It was full, and now somebody left.
        Assert.Empty(Look(board, 5, Party with { Filled = 4 }));
        Assert.Equal([1ul], Look(board, 6, Party));
        board.Clear();
        Assert.Null(board.UpdatedAt);
        Assert.Equal([1ul], Look(board, 7, Party));
    }

    private static List<ulong> Look(PartyBoard board, int minute, params PartyListing[] parties)
    {
        foreach (var party in parties)
            board.Receive(party, Now.AddMinutes(minute));
        Assert.True(board.Settle(Now.AddMinutes(minute).AddSeconds(2)));
        return [.. board.TakeNew(x => PartyMatch.FindProblem(x, Wish, Seeker) is null).Select(x => x.Id)];
    }

    [Fact]
    public void NeverAsksTooOften()
    {
        var pace = new PartyPace();
        Assert.False(pace.Take(Now, 15));
        pace.Start(Now, 1);
        Assert.True(pace.Take(Now, 1));
        Assert.False(pace.Take(Now.AddSeconds(14), 1));
        // Not even by switching it off and on.
        pace.Stop();
        pace.Start(Now.AddSeconds(14), 1);
        Assert.False(pace.Take(Now.AddSeconds(14), 1));
        Assert.True(pace.Take(Now.AddSeconds(15), 1));
        Assert.False(pace.Take(Now.AddSeconds(44), 30));
        Assert.True(pace.Take(Now.AddSeconds(45), 30));
    }

    [Fact]
    public void EndsAfterItsTime()
    {
        var pace = new PartyPace();
        Assert.False(pace.IsOver(Now));
        pace.Start(Now, 1);
        Assert.False(pace.IsOver(Now.AddSeconds(59)));
        Assert.Equal(TimeSpan.FromSeconds(1), pace.Left(Now.AddSeconds(59)));
        Assert.True(pace.IsOver(Now.AddSeconds(60)));
        Assert.False(pace.Take(Now.AddSeconds(60), 15));
        pace.Stop();
        Assert.False(pace.IsOver(Now.AddSeconds(60)));
    }
}
