using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using FariyadSetu.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FariyadSetu.Api.Services;

/// <summary>Format helpers for BTD-YY-NNNNN, kept separate so they can be tested without a database.</summary>
public static partial class TicketNumber
{
    public const string Prefix = "BTD";

    /// <summary>Format(2026, 412) -> "BTD-26-00412".</summary>
    public static string Format(int year, int sequence)
    {
        if (sequence is < 1 or > 99999)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sequence), sequence, "A year holds at most 99999 tickets in this format.");
        }
        var yy = year % 100;
        return $"{Prefix}-{yy:D2}-{sequence:D5}";
    }

    public static bool IsValid(string? ticketNo) =>
        ticketNo is not null && Pattern().IsMatch(ticketNo);

    /// <summary>Pulls the year and sequence back out. Returns false for anything malformed.</summary>
    public static bool TryParse(string? ticketNo, out int year, out int sequence)
    {
        year = 0;
        sequence = 0;
        if (ticketNo is null) return false;

        var m = Pattern().Match(ticketNo);
        if (!m.Success) return false;

        year = 2000 + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        sequence = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        return true;
    }

    [GeneratedRegex(@"^BTD-(\d{2})-(\d{5})$")]
    private static partial Regex Pattern();
}

public interface ITicketNumberGenerator
{
    Task<string> NextAsync(DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>
/// Hands out the next ticket number for the year.
///
/// The counter lives in ticket_sequence and is bumped with a single INSERT ... ON CONFLICT
/// DO UPDATE ... RETURNING, so two complaints arriving at the same moment can never be given
/// the same number - PostgreSQL serialises them on the row.
/// </summary>
public class TicketNumberGenerator : ITicketNumberGenerator
{
    private readonly AppDbContext _db;

    public TicketNumberGenerator(AppDbContext db) => _db = db;

    public async Task<string> NextAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var year = now.Year;

        if (_db.Database.IsRelational())
        {
            // Plain ADO rather than EF's SqlQuery: EF always wraps SqlQuery in a surrounding
            // SELECT, and PostgreSQL does not allow composing over INSERT ... RETURNING.
            var connection = _db.Database.GetDbConnection();
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed) await _db.Database.OpenConnectionAsync(ct);

            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO ticket_sequence (year, last_number)
                    VALUES (@year, 1)
                    ON CONFLICT (year) DO UPDATE SET last_number = ticket_sequence.last_number + 1
                    RETURNING last_number
                    """;

                var parameter = command.CreateParameter();
                parameter.ParameterName = "year";
                parameter.Value = year;
                command.Parameters.Add(parameter);

                // Join the ambient transaction when the caller has one open.
                if (_db.Database.CurrentTransaction is { } transaction)
                {
                    command.Transaction = transaction.GetDbTransaction();
                }

                var scalar = await command.ExecuteScalarAsync(ct)
                    ?? throw new InvalidOperationException("ticket_sequence returned no number.");

                return TicketNumber.Format(year, Convert.ToInt32(scalar));
            }
            finally
            {
                if (wasClosed) await _db.Database.CloseConnectionAsync();
            }
        }

        // In-memory provider (tests only) - no SQL, so bump the entity instead.
        var row = await _db.TicketSequences.FirstOrDefaultAsync(x => x.Year == year, ct);
        if (row is null)
        {
            row = new Domain.TicketSequence { Year = year, LastNumber = 1 };
            _db.TicketSequences.Add(row);
        }
        else
        {
            row.LastNumber++;
        }
        await _db.SaveChangesAsync(ct);
        return TicketNumber.Format(year, row.LastNumber);
    }
}
