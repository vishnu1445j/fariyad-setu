using System.Text.Json;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Api.Data;

/// <summary>
/// Loads everything in /data into the database: jurisdictions, branches, officers, the
/// taxonomy, the routing and SLA rules, and the holiday calendar.
///
/// Idempotent - rows are matched on their code and updated in place, so running it again
/// after editing a CSV picks the edits up without losing tickets that point at those rows.
/// </summary>
public class DataSeeder
{
    private readonly AppDbContext _db;
    private readonly IFieldProtector _protector;
    private readonly IPasswordHasher _passwords;
    private readonly ILogger<DataSeeder> _log;
    private readonly string _dataDir;
    private readonly string _demoPassword;

    public DataSeeder(
        AppDbContext db,
        IFieldProtector protector,
        IPasswordHasher passwords,
        IConfiguration config,
        ILogger<DataSeeder> log)
    {
        _db = db;
        _protector = protector;
        _passwords = passwords;
        _log = log;

        _dataDir = config["DataDir"]
            ?? throw new InvalidOperationException("DataDir is not configured - is infra/.env present?");
        _demoPassword = config["DEMO_OFFICER_PASSWORD"] ?? "demo1234";
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        _log.LogInformation("Seeding master data from {DataDir}", _dataDir);

        var branches = await SeedBranchesAsync(ct);
        var jurisdictions = await SeedJurisdictionsAsync(ct);
        var subCategories = await SeedTaxonomyAsync(ct);
        await SeedRoutingRulesAsync(branches, subCategories, ct);
        await SeedOfficersAsync(branches, jurisdictions, ct);
        await SeedHolidaysAsync(ct);

        _log.LogInformation(
            "Seed complete: {Jurisdictions} jurisdictions, {Branches} branches, {Officers} officers, " +
            "{SubCategories} sub-categories, {Rules} routing rules, {Holidays} holidays",
            await _db.Jurisdictions.CountAsync(ct), await _db.Branches.CountAsync(ct),
            await _db.Officers.CountAsync(ct), await _db.SubCategories.CountAsync(ct),
            await _db.RoutingRules.CountAsync(ct), await _db.Holidays.CountAsync(ct));
    }

    private async Task<Dictionary<string, Branch>> SeedBranchesAsync(CancellationToken ct)
    {
        var rows = Csv.ReadFile(Path.Combine(_dataDir, "masters", "branches.csv"));
        var existing = await _db.Branches.ToDictionaryAsync(b => b.Code, ct);

        foreach (var row in rows)
        {
            var code = row.Str("code");
            if (!existing.TryGetValue(code, out var branch))
            {
                branch = new Branch { Code = code };
                _db.Branches.Add(branch);
                existing[code] = branch;
            }
            branch.NameGu = row.Str("name_gu");
            branch.NameEn = row.Str("name_en");
            branch.Levels = row.Str("levels");
            branch.IsExternal = row.Str("is_external") is "1" or "true";
        }

        await _db.SaveChangesAsync(ct);
        return existing;
    }

    private async Task<Dictionary<string, Jurisdiction>> SeedJurisdictionsAsync(CancellationToken ct)
    {
        var rows = Csv.ReadFile(Path.Combine(_dataDir, "masters", "jurisdictions.csv"));
        var existing = await _db.Jurisdictions.ToDictionaryAsync(j => j.Code, ct);

        // First pass: the rows themselves. Parents are wired up afterwards, because a child
        // can appear in the file before its parent.
        foreach (var row in rows)
        {
            var code = row.Str("code");
            if (!existing.TryGetValue(code, out var jurisdiction))
            {
                jurisdiction = new Jurisdiction { Code = code };
                _db.Jurisdictions.Add(jurisdiction);
                existing[code] = jurisdiction;
            }
            jurisdiction.Level = Enum.Parse<JurisdictionLevel>(row.Str("level"), ignoreCase: true);
            jurisdiction.NameGu = row.Str("name_gu");
            jurisdiction.NameEn = row.Str("name_en");
            jurisdiction.LgdCode = row.StrOrNull("lgd_code");
            jurisdiction.Lat = row.Double("lat");
            jurisdiction.Lng = row.Double("lng");
            jurisdiction.IsSample = row.Bool("is_sample");
            jurisdiction.Notes = row.StrOrNull("notes");
        }
        await _db.SaveChangesAsync(ct);

        foreach (var row in rows)
        {
            var parentCode = row.StrOrNull("parent_code");
            if (parentCode is null) continue;

            if (!existing.TryGetValue(parentCode, out var parent))
            {
                throw new InvalidOperationException(
                    $"jurisdictions.csv: {row.Str("code")} points at parent '{parentCode}', which is not in the file.");
            }
            existing[row.Str("code")].ParentId = parent.Id;
        }
        await _db.SaveChangesAsync(ct);

        return existing;
    }

    private async Task<Dictionary<string, SubCategory>> SeedTaxonomyAsync(CancellationToken ct)
    {
        var path = Path.Combine(_dataDir, "taxonomy.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"taxonomy.json not found at {path}", path);
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var categories = await _db.Categories.ToDictionaryAsync(c => c.Code, ct);
        var subCategories = await _db.SubCategories.ToDictionaryAsync(s => s.Code, ct);

        var categoryOrder = 0;
        foreach (var catJson in doc.RootElement.GetProperty("categories").EnumerateArray())
        {
            var code = catJson.GetProperty("code").GetString()!;
            if (!categories.TryGetValue(code, out var category))
            {
                category = new Category { Code = code };
                _db.Categories.Add(category);
                categories[code] = category;
            }
            category.NameGu = catJson.GetProperty("name_gu").GetString()!;
            category.NameEn = catJson.GetProperty("name_en").GetString()!;
            category.Icon = catJson.TryGetProperty("icon", out var icon) ? icon.GetString() : null;
            category.DefaultPriority = ParsePriority(catJson.GetProperty("default_priority").GetString());
            category.SortOrder = categoryOrder++;

            await _db.SaveChangesAsync(ct);

            var subOrder = 0;
            foreach (var subJson in catJson.GetProperty("sub_categories").EnumerateArray())
            {
                var subCode = subJson.GetProperty("code").GetString()!;
                if (!subCategories.TryGetValue(subCode, out var sub))
                {
                    sub = new SubCategory { Code = subCode };
                    _db.SubCategories.Add(sub);
                    subCategories[subCode] = sub;
                }
                sub.CategoryId = category.Id;
                sub.NameGu = subJson.GetProperty("name_gu").GetString()!;
                sub.NameEn = subJson.GetProperty("name_en").GetString()!;
                sub.DefaultPriority = ParsePriority(subJson.GetProperty("default_priority").GetString());
                sub.SortOrder = subOrder++;
            }
        }

        await _db.SaveChangesAsync(ct);
        return subCategories;
    }

    private async Task SeedRoutingRulesAsync(
        Dictionary<string, Branch> branches, Dictionary<string, SubCategory> subCategories, CancellationToken ct)
    {
        var rows = Csv.ReadFile(Path.Combine(_dataDir, "sla.csv"));
        var existing = await _db.RoutingRules.ToDictionaryAsync(r => r.SubCategoryId, ct);

        foreach (var row in rows)
        {
            var subCode = row.Str("sub_category_code");
            if (!subCategories.TryGetValue(subCode, out var sub))
            {
                throw new InvalidOperationException(
                    $"sla.csv has a rule for '{subCode}', which is not in taxonomy.json. Run python data/validate.py.");
            }
            if (!branches.TryGetValue(row.Str("branch_code"), out var branch))
            {
                throw new InvalidOperationException(
                    $"sla.csv routes '{subCode}' to branch '{row.Str("branch_code")}', which is not in branches.csv.");
            }

            if (!existing.TryGetValue(sub.Id, out var rule))
            {
                rule = new RoutingRule { SubCategoryId = sub.Id };
                _db.RoutingRules.Add(rule);
                existing[sub.Id] = rule;
            }
            rule.Level = Enum.Parse<RoutingLevel>(row.Str("level"), ignoreCase: true);
            rule.BranchId = branch.Id;
            rule.SlaDays = row.Int("sla_days", 15);
            rule.Priority = ParsePriority(row.Str("priority"));
            rule.IsSample = row.Bool("is_sample");
            rule.SourceNote = row.StrOrNull("source_note");
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task SeedOfficersAsync(
        Dictionary<string, Branch> branches, Dictionary<string, Jurisdiction> jurisdictions, CancellationToken ct)
    {
        var rows = Csv.ReadFile(Path.Combine(_dataDir, "masters", "officers.csv"));
        var existing = await _db.Officers.ToDictionaryAsync(o => o.Code, ct);

        foreach (var row in rows)
        {
            var code = row.Str("code");
            if (!existing.TryGetValue(code, out var officer))
            {
                officer = new Officer { Code = code };
                _db.Officers.Add(officer);
                existing[code] = officer;
            }

            officer.NameGu = row.Str("name_gu");
            officer.NameEn = row.Str("name_en");
            officer.Role = ParseRole(row.Str("role"));
            officer.DesignationGu = row.StrOrNull("designation_gu");
            officer.DesignationEn = row.StrOrNull("designation_en");
            officer.Email = row.StrOrNull("email");
            officer.IsSample = row.Bool("is_sample");
            officer.IsActive = true;

            var jurisdictionCode = row.Str("jurisdiction_code");
            if (!jurisdictions.TryGetValue(jurisdictionCode, out var jurisdiction))
            {
                throw new InvalidOperationException(
                    $"officers.csv: {code} sits in jurisdiction '{jurisdictionCode}', which is not in jurisdictions.csv.");
            }
            officer.JurisdictionId = jurisdiction.Id;

            var branchCode = row.StrOrNull("branch_code");
            officer.BranchId = branchCode is null
                ? null
                : branches.TryGetValue(branchCode, out var branch)
                    ? branch.Id
                    : throw new InvalidOperationException(
                        $"officers.csv: {code} belongs to branch '{branchCode}', which is not in branches.csv.");

            var mobile = row.StrOrNull("mobile");
            if (mobile is not null)
            {
                var protectedMobile = _protector.Protect(mobile);
                officer.MobileEnc = protectedMobile.Cipher;
                officer.MobileHash = protectedMobile.Hash;
                officer.MobileLast4 = protectedMobile.Last4;
            }

            // Sample officers all share the demo password. Real officers will set their own.
            officer.PasswordHash ??= _passwords.Hash(_demoPassword);
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task SeedHolidaysAsync(CancellationToken ct)
    {
        var dir = Path.Combine(_dataDir, "masters");
        var files = Directory.GetFiles(dir, "holidays_*.csv");
        if (files.Length == 0)
        {
            _log.LogWarning("No holidays_*.csv found in {Dir} - the SLA clock will count weekends only", dir);
            return;
        }

        var existing = await _db.Holidays.ToDictionaryAsync(h => h.Date, ct);

        foreach (var file in files)
        {
            foreach (var row in Csv.ReadFile(file))
            {
                if (!DateOnly.TryParse(row.Str("date"), out var date))
                {
                    _log.LogWarning("Skipping holiday row with unreadable date {Date}", row.Str("date"));
                    continue;
                }

                if (!existing.TryGetValue(date, out var holiday))
                {
                    holiday = new Holiday { Date = date };
                    _db.Holidays.Add(holiday);
                    existing[date] = holiday;
                }
                holiday.NameGu = row.Str("name_gu");
                holiday.NameEn = row.Str("name_en");
                holiday.Type = row.StrOrNull("type");
                holiday.IsConfirmed = row.Bool("is_confirmed");
                holiday.Notes = row.StrOrNull("notes");
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    private static Priority ParsePriority(string? value) =>
        Enum.TryParse<Priority>(value, ignoreCase: true, out var p) ? p : Priority.P3;

    /// <summary>officers.csv uses snake_case roles; the enum is PascalCase.</summary>
    private static OfficerRole ParseRole(string value) => value.ToLowerInvariant() switch
    {
        "operator" => OfficerRole.Operator,
        "talati" => OfficerRole.Talati,
        "branch_officer" => OfficerRole.BranchOfficer,
        "tdo" => OfficerRole.Tdo,
        "ddo" => OfficerRole.Ddo,
        "admin" => OfficerRole.Admin,
        "external_contact" => OfficerRole.ExternalContact,
        _ => throw new InvalidOperationException($"officers.csv has unknown role '{value}'.")
    };
}
