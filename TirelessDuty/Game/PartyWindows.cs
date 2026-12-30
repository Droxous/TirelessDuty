using Dalamud.Game.Gui.PartyFinder.Types;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using TirelessDuty.Core;

namespace TirelessDuty.Game;

/// <summary>The game's own Party Finder and its windows. Framework thread only.</summary>
internal static unsafe class PartyWindows
{
    private const string Finder = "LookingForGroup";
    private const string Details = "LookingForGroupDetail";
    private const string Criteria = "LookingForGroupCondition";

    private static AgentLookingForGroup* Agent => AgentLookingForGroup.Instance();

    public static bool IsFinderOpen => GameUi.IsOpen(Finder);

    public static bool IsCriteriaOpen => GameUi.IsOpen(Criteria);

    /// <summary>The player is reading or answering something there, which a new list could disturb.</summary>
    public static bool IsInUse => GameUi.IsOpen(Details) || IsCriteriaOpen || GameUi.IsOpen(GameUi.YesNo);

    /// <summary>The player has a party in there already.</summary>
    public static bool IsRecruiting => Agent != null && Agent->OwnListingId != 0;

    /// <summary>Copies what the game tells about a party.</summary>
    public static PartyListing Read(IPartyFinderListing listing, DateTime now)
    {
        var jobs = listing.RawJobsPresent.ToArray();
        return new PartyListing(listing.Id, listing.DutyType == DutyType.Normal ? listing.RawDuty : 0u)
        {
            Leader = $"{listing.Name.TextValue} ({listing.HomeWorld.ValueNullable?.Name.ExtractText()})",
            Comment = listing.Description.TextValue,
            Category = (uint)listing.Category,
            Slots = listing.SlotsAvailable,
            Filled = listing.SlotsFilled,
            Seats = [.. listing.Slots.Select((x, i) => new PartySeat([.. x.Accepting.Select(y => y.ClassJob(Svc.Data)?.RowId ?? 0)], i < jobs.Length ? jobs[i] : 0u))],
            ItemLevel = listing.MinimumItemLevel,
            Loot = LootOf((int)listing.LootRules),
            // These two aren't asked by the flag, since that says yes when there is none at all.
            IsUnrestricted = listing.DutyFinderSettings.HasFlag(DutyFinderSettingsFlags.UnrestrictedParty),
            HasPassword = listing.SearchArea.HasFlag(SearchAreaFlags.Private),
            EachJobOnce = listing.SearchArea.HasFlag(SearchAreaFlags.OnePlayerPerJob),
            IsOwn = listing.ContentId == Svc.PlayerState.ContentId,
            EndsAt = now.AddSeconds(listing.SecondsRemaining),
        };
    }

    public static bool OpenFinder()
    {
        if (Agent == null || !Agent->IsActivatable())
            return false;
        if (!IsFinderOpen)
            Agent->Show();
        return true;
    }

    /// <summary>Asks for the list again, as it is set in the game's window. Returns false when that isn't possible.</summary>
    public static bool Refresh()
    {
        if (Agent == null || !IsFinderOpen || AgentLookingForGroup.Addresses.RequestListingsUpdate.Value == 0)
            return false;
        Agent->RequestListingsUpdate();
        return true;
    }

    /// <summary>Opens the game's window about a party. Returns false when that isn't possible.</summary>
    public static bool Open(ulong party)
    {
        if (Agent == null || AgentLookingForGroup.Addresses.OpenListing.Value == 0)
            return false;
        Agent->OpenListing(party);
        return true;
    }

    public static bool Shows(ulong party) => Agent != null && GameUi.IsOpen(Details) && Agent->LastViewedListing.ListingId == party;

    /// <summary>Why the party that is shown isn't joined right away, or null.</summary>
    public static string? FindProblem(PartyListing party, PartyWish wish)
    {
        ref var shown = ref Agent->LastViewedListing;
        if (shown.LeaderContentId == Svc.PlayerState.ContentId)
            return "It is your own.";
        if (shown.JoinConditionFlags.HasFlag(AgentLookingForGroup.JoinCondition.Private))
            return "It has a password.";
        if (shown.DutyId != party.Duty)
            return "It is for another duty now.";
        return PartyMatch.FindLanguageProblem((PartyLanguages)shown.LanguageFlags, wish);
    }

    /// <summary>Presses the button for joining. Returns false when the game doesn't allow it.</summary>
    public static bool PressJoin(ulong party)
    {
        if (!Shows(party))
            return false;
        var addon = (AddonLookingForGroupDetail*)GameUi.Get(Details);
        return GameUi.Click(&addon->AtkUnitBase, addon->JoinPartyButton);
    }

    /// <summary>Whether the question that is open is the one about joining this party.</summary>
    public static bool AsksToJoin(ulong party)
    {
        var question = GameUi.Get(GameUi.YesNo);
        return question != null && Agent != null && Agent->LastViewedListing.ListingId == party && Agent->JoinConfirmAddonId != 0 && Agent->JoinConfirmAddonId == question->Id;
    }

    /// <summary>Fills in what is known and opens the window for recruiting. Returns false when the game doesn't allow it.</summary>
    /// <param name="category">What the game counts the duty as, or zero when that isn't known.</param>
    public static bool Recruit(DutyInfo duty, uint category, PartyWish wish)
    {
        var addon = (AddonLookingForGroup*)GameUi.Get(Finder);
        if (addon == null || Agent == null || IsRecruiting || addon->RecruitMembersButton == null || !addon->RecruitMembersButton->IsEnabled)
            return false;

        ref var criteria = ref Agent->StoredRecruitmentInfo;
        // The slots belong to the size of the party, and only the game knows how to change them.
        if (category != 0 && criteria.NumberOfSlotsInMainParty == duty.PartySize && Math.Max((int)criteria.NumberOfGroups, 1) == duty.Parties)
            (criteria.SelectedCategory, criteria.SelectedDutyId) = ((AgentLookingForGroup.DutyCategory)category, (ushort)duty.Id);
        if (wish.Sync == PartySync.Unrestricted)
            criteria.DutyFinderSettingFlags |= AgentLookingForGroup.DutyFinderSetting.UnrestrictedParty;
        else if (wish.Sync == PartySync.Restricted)
            criteria.DutyFinderSettingFlags &= ~AgentLookingForGroup.DutyFinderSetting.UnrestrictedParty;
        if (wish.Loot != PartyLoot.Any)
            criteria.LootRule = (AgentLookingForGroup.LootRule)(wish.Loot - PartyLoot.Normal);
        if (wish.Languages != PartyLanguages.None)
            criteria.LanguageFlags = (AgentLookingForGroup.Language)wish.Languages;
        return GameUi.Click((AtkUnitBase*)addon, addon->RecruitMembersButton);
    }

    public static bool RecruitsFor(uint duty) => Agent != null && Agent->StoredRecruitmentInfo.SelectedDutyId == duty;

    /// <summary>What the game counts a duty as, or zero. It has its own opinion on which ones are high-end.</summary>
    public static uint CategoryOf(DutyInfo duty) => (uint)(duty switch
    {
        { IsHighEnd: true } => DutyCategory.None,
        { Kind: DutyKind.Dungeon } => DutyCategory.Dungeons,
        { Kind: DutyKind.Guildhest } => DutyCategory.GuildQuests,
        { Kind: DutyKind.Trial } => DutyCategory.Trials,
        { Kind: DutyKind.Raid or DutyKind.AllianceRaid } => DutyCategory.Raids,
        { Kind: DutyKind.Variant } => DutyCategory.VCDungeonFinder,
        _ => DutyCategory.None,
    });

    private static PartyLoot LootOf(int rule) => rule is >= 0 and <= PartyLoot.Lootmaster - PartyLoot.Normal ? PartyLoot.Normal + rule : PartyLoot.Any;
}
