using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Tests;

/// <summary>A clock the tests can move, so SLA and escalation behaviour is not wall-clock dependent.</summary>
public class TestTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public TestTimeProvider(DateTimeOffset now) => _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
    public void Set(DateTimeOffset now) => _now = now;
}

/// <summary>
/// A small but realistic world to test against: one district, one taluka, one Gram Panchayat,
/// one village, and enough branches, officers and routing rules to exercise every path the
/// routing engine can take.
///
/// It mirrors the shape of the real master data rather than its size - the point is that the
/// rules work, which is what breaks when someone edits data/sla.csv.
/// </summary>
public sealed class TestWorld : IDisposable
{
    public AppDbContext Db { get; }
    public TestTimeProvider Clock { get; }
    public IFieldProtector Protector { get; }

    /// <summary>One bus per world. Subscribe before acting, then drain with <see cref="Drain"/>.</summary>
    public TicketEventBus Bus { get; } = new(NullLogger<TicketEventBus>.Instance);

    // Jurisdictions
    public Jurisdiction District { get; private set; } = null!;
    public Jurisdiction Taluka { get; private set; } = null!;
    public Jurisdiction GramPanchayat { get; private set; } = null!;
    public Jurisdiction Village { get; private set; } = null!;

    // Branches
    public Branch WaterBranch { get; private set; } = null!;
    public Branch ConstructionBranch { get; private set; } = null!;
    public Branch SocialJusticeBranch { get; private set; } = null!;
    public Branch ElectricityExternal { get; private set; } = null!;
    public Branch PanchayatBranch { get; private set; } = null!;

    // Officers
    public Officer Talati { get; private set; } = null!;
    public Officer ConstructionOfficer { get; private set; } = null!;
    /// <summary>Holds Water Supply at taluka level - the Talati's branch head for water tickets.</summary>
    public Officer WaterOfficer { get; private set; } = null!;
    public Officer SocialJusticeOfficer { get; private set; } = null!;
    public Officer Tdo { get; private set; } = null!;
    public Officer Ddo { get; private set; } = null!;
    public Officer ElectricityContact { get; private set; } = null!;

    // Sub-categories, each with a routing rule at a different level
    public SubCategory WaterNoSupply { get; private set; } = null!;     // GramPanchayat, 2 days, P1
    public SubCategory RoadDamaged { get; private set; } = null!;       // Taluka, 15 days, P3
    public SubCategory PensionOldAge { get; private set; } = null!;     // District, 21 days, P2
    public SubCategory FallenWire { get; private set; } = null!;        // External, 1 day, P1
    public SubCategory NoRuleSubject { get; private set; } = null!;     // deliberately has no rule

    public TestWorld(DateTimeOffset? now = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"fariyad-test-{Guid.NewGuid()}")
            .Options;

        Db = new AppDbContext(options);
        Clock = new TestTimeProvider(now ?? new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero)); // a Monday
        Protector = new FieldProtector(Convert.ToBase64String(new byte[32]));

        Seed();
    }

    private void Seed()
    {
        District = new Jurisdiction { Code = "D-BTD", Level = JurisdictionLevel.District, NameGu = "બોટાદ", NameEn = "Botad" };
        Taluka = new Jurisdiction { Code = "T-BOT", Level = JurisdictionLevel.Taluka, NameGu = "બોટાદ", NameEn = "Botad", ParentId = District.Id };
        GramPanchayat = new Jurisdiction { Code = "GP-BOT-01", Level = JurisdictionLevel.GramPanchayat, NameGu = "નમૂના ગ્રામ પંચાયત", NameEn = "Sample GP", ParentId = Taluka.Id };
        Village = new Jurisdiction { Code = "GP-BOT-01-V1", Level = JurisdictionLevel.Village, NameGu = "નમૂના ગામ", NameEn = "Sample Village", ParentId = GramPanchayat.Id, IsSample = true };
        Db.Jurisdictions.AddRange(District, Taluka, GramPanchayat, Village);

        WaterBranch = new Branch { Code = "water_supply", NameGu = "પાણી પુરવઠા શાખા", NameEn = "Water Supply", Levels = "GramPanchayat|Taluka|District" };
        ConstructionBranch = new Branch { Code = "construction", NameGu = "બાંધકામ શાખા", NameEn = "Construction", Levels = "Taluka|District" };
        SocialJusticeBranch = new Branch { Code = "social_justice", NameGu = "સમાજ કલ્યાણ શાખા", NameEn = "Social Justice", Levels = "District" };
        PanchayatBranch = new Branch { Code = "panchayat", NameGu = "પંચાયત શાખા", NameEn = "Panchayat", Levels = "GramPanchayat|Taluka|District" };
        ElectricityExternal = new Branch { Code = "electricity_ext", NameGu = "વીજ કંપની", NameEn = "Electricity company", Levels = "External", IsExternal = true };
        Db.Branches.AddRange(WaterBranch, ConstructionBranch, SocialJusticeBranch, PanchayatBranch, ElectricityExternal);

        // The Talati holds no specific branch - they are the catch-all at Gram Panchayat level.
        Talati = Officer("TAL_GP_BOT_01", OfficerRole.Talati, PanchayatBranch.Id, GramPanchayat.Id, "9999900001");
        ConstructionOfficer = Officer("BO_BOT_CONSTRUCTION", OfficerRole.BranchOfficer, ConstructionBranch.Id, Taluka.Id, "9999900002");
        WaterOfficer = Officer("BO_BOT_WATER_SUPPLY", OfficerRole.BranchOfficer, WaterBranch.Id, Taluka.Id, "9999900007");
        SocialJusticeOfficer = Officer("BO_D_SOCIAL_JUSTICE", OfficerRole.BranchOfficer, SocialJusticeBranch.Id, District.Id, "9999900003");
        Tdo = Officer("TDO_BOT", OfficerRole.Tdo, null, Taluka.Id, "9999900004");
        Ddo = Officer("DDO_BTD", OfficerRole.Ddo, null, District.Id, "9999900005");
        ElectricityContact = Officer("EXT_ELEC", OfficerRole.ExternalContact, ElectricityExternal.Id, District.Id, "9999900006");
        Db.Officers.AddRange(Talati, ConstructionOfficer, WaterOfficer, SocialJusticeOfficer, Tdo, Ddo, ElectricityContact);

        var water = new Category { Code = "water", NameGu = "પાણી", NameEn = "Water" };
        var roads = new Category { Code = "roads", NameGu = "રસ્તા", NameEn = "Roads" };
        var pension = new Category { Code = "pension", NameGu = "પેન્શન", NameEn = "Pension" };
        var electricity = new Category { Code = "electricity", NameGu = "વીજળી", NameEn = "Electricity" };
        Db.Categories.AddRange(water, roads, pension, electricity);

        WaterNoSupply = Sub("water_no_supply", water.Id, "પીવાનું પાણી આવતું નથી", Priority.P1);
        RoadDamaged = Sub("road_damaged", roads.Id, "રસ્તો તૂટેલો", Priority.P3);
        PensionOldAge = Sub("pen_oldage", pension.Id, "વૃદ્ધ પેન્શન", Priority.P2);
        FallenWire = Sub("elec_wire_fallen", electricity.Id, "વીજ વાયર પડ્યો", Priority.P1);
        NoRuleSubject = Sub("oth_no_rule", water.Id, "નિયમ વગરનો વિષય", Priority.P3);
        Db.SubCategories.AddRange(WaterNoSupply, RoadDamaged, PensionOldAge, FallenWire, NoRuleSubject);

        Db.RoutingRules.AddRange(
            Rule(WaterNoSupply.Id, RoutingLevel.GramPanchayat, WaterBranch.Id, 2, Priority.P1),
            Rule(RoadDamaged.Id, RoutingLevel.Taluka, ConstructionBranch.Id, 15, Priority.P3),
            Rule(PensionOldAge.Id, RoutingLevel.District, SocialJusticeBranch.Id, 21, Priority.P2),
            Rule(FallenWire.Id, RoutingLevel.External, ElectricityExternal.Id, 1, Priority.P1));

        // 2026-03-05 is a Thursday - a mid-week holiday is the interesting case for SLA maths.
        Db.Holidays.Add(new Holiday
        {
            Date = new DateOnly(2026, 3, 5),
            NameGu = "નમૂના રજા",
            NameEn = "Sample holiday",
            IsConfirmed = false
        });

        Db.SaveChanges();
    }

    private Officer Officer(string code, OfficerRole role, Guid? branchId, Guid jurisdictionId, string mobile)
    {
        var p = Protector.Protect(mobile);
        return new Officer
        {
            Code = code,
            NameGu = $"નમૂના {code}",
            NameEn = $"Sample {code}",
            Role = role,
            BranchId = branchId,
            JurisdictionId = jurisdictionId,
            MobileEnc = p.Cipher,
            MobileHash = p.Hash,
            MobileLast4 = p.Last4,
            IsSample = true,
            IsActive = true
        };
    }

    private static SubCategory Sub(string code, Guid categoryId, string nameGu, Priority priority) =>
        new() { Code = code, CategoryId = categoryId, NameGu = nameGu, NameEn = code, DefaultPriority = priority };

    private static RoutingRule Rule(Guid subId, RoutingLevel level, Guid branchId, int slaDays, Priority priority) =>
        new() { SubCategoryId = subId, Level = level, BranchId = branchId, SlaDays = slaDays, Priority = priority, IsSample = true };

    // ---------------------------------------------------------------- services under test

    public RoutingEngine Routing() => new(Db, NullLogger<RoutingEngine>.Instance);

    public WorkingDayCalculator WorkingDays() => new(Db);

    public SlaClock Sla() => new(WorkingDays());

    public EscalationService Escalation() =>
        new(Db, Sla(), Bus, Clock, NullLogger<EscalationService>.Instance);

    /// <summary>Stands in for the Python AI service. Tests set what it answers.</summary>
    public FakeAiClient Ai { get; } = new();

    public DuplicateDetector Duplicates() => new(Db, Ai, NullLogger<DuplicateDetector>.Instance);

    public AiComplaintAnalyzer AiAnalyzer() => new(Ai, NullLogger<AiComplaintAnalyzer>.Instance);

    public TicketService Tickets(IComplaintAnalyzer? analyzer = null) =>
        new(Db,
            Routing(),
            new TicketNumberGenerator(Db),
            Sla(),
            analyzer ?? new ManualComplaintAnalyzer(),
            Duplicates(),
            Protector,
            Bus,
            NullLogger<TicketService>.Instance,
            Clock);

    /// <summary>
    /// The seeder is null on purpose: it reads /data from disk and only /demo/reset uses it.
    /// Fast-forward, which is what the tests exercise, never touches it.
    /// </summary>
    public DemoService Demo() =>
        new(Db, Sla(), WorkingDays(), Escalation(), seeder: null!,
            new DashboardService(Db, Clock, NullLogger<DashboardService>.Instance), Clock, NullLogger<DemoService>.Instance);

    /// <summary>A water complaint from the sample village: Gram Panchayat level, 2 working days, P1.</summary>
    public Task<Ticket> FileWaterComplaintAsync(string mobile = "9876543210") =>
        Tickets().CreateAsync(new CreateTicketRequest(
            "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", mobile, null,
            Village.Code, null, WaterNoSupply.Code, TicketChannel.CitizenApp, null));

    /// <summary>Everything published to a subscription so far.</summary>
    public static List<TicketChanged> Drain(System.Threading.Channels.ChannelReader<TicketChanged> reader)
    {
        var events = new List<TicketChanged>();
        while (reader.TryRead(out var e)) events.Add(e);
        return events;
    }

    public void Dispose() => Db.Dispose();
}
