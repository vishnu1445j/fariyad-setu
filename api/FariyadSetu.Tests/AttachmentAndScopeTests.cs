using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FariyadSetu.Tests;

/// <summary>
/// Step 5 additions on the API side: files on tickets, and the rule that an officer can only
/// open tickets in their own jurisdiction - for single tickets, not just the queue.
/// </summary>
public class AttachmentAndScopeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fariyad-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        var outside = Path.Combine(_root, "..", Path.GetFileName(_root) + "-outside.txt");
        if (File.Exists(outside)) File.Delete(outside);
    }

    private AttachmentService Attachments(TestWorld w) =>
        new(w.Db, w.Bus, w.Clock, new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RepoRoot"] = _root })
            .Build());

    private static MemoryStream Bytes(int n) => new(Enumerable.Repeat((byte)0xAB, n).ToArray());

    // ---------------------------------------------------------------- attachments

    [Fact]
    public async Task A_proof_photo_is_stored_under_uploads_and_recorded_in_the_timeline()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        var a = await Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.ProofPhoto,
            "IMG_2041.jpg", "image/jpeg", Bytes(1024));

        Assert.Equal(1024, a.SizeBytes);
        Assert.StartsWith("uploads/proofphoto/", a.StoragePath);
        Assert.True(File.Exists(Path.Combine(_root, a.StoragePath)));

        var e = await w.Db.TicketEvents.SingleAsync(x => x.TicketId == ticket.Id && x.Type == TicketEventType.AttachmentAdded);
        Assert.Equal(ActorKind.Officer, e.ActorKind);
        Assert.Equal(w.Talati.Id, e.ActorOfficerId);
    }

    [Fact]
    public async Task The_name_on_disk_is_ours_not_the_uploaders()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        // A hostile name must neither escape uploads/ nor survive as a path.
        var a = await Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.Photo,
            @"..\..\..\Windows\evil.jpg", "image/jpeg", Bytes(10));

        Assert.Equal("evil.jpg", a.FileName);
        Assert.DoesNotContain("..", a.StoragePath);
        Assert.EndsWith(a.Id + ".jpg", a.StoragePath);

        var found = await Attachments(w).FindAsync(a.Id);
        Assert.NotNull(found);
        Assert.StartsWith(Path.GetFullPath(Path.Combine(_root, "uploads")), found!.Value.FullPath);
    }

    [Theory]
    [InlineData(AttachmentKind.ProofPhoto, "application/pdf")]
    [InlineData(AttachmentKind.ProofPhoto, "image/gif")]
    [InlineData(AttachmentKind.Photo, "audio/webm")]
    [InlineData(AttachmentKind.Audio, "image/jpeg")]
    [InlineData(AttachmentKind.Audio, "application/octet-stream")]
    public async Task The_wrong_kind_of_file_is_refused(AttachmentKind kind, string contentType)
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            Attachments(w).AddAsync(ticket.Id, w.Talati.Id, kind, "f", contentType, Bytes(10)));
    }

    [Fact]
    public async Task Browser_audio_with_a_codec_parameter_is_accepted()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        var a = await Attachments(w).AddAsync(ticket.Id, null, AttachmentKind.Audio,
            "recording.webm", "audio/webm;codecs=opus", Bytes(100));

        Assert.Equal("audio/webm", a.ContentType);
        Assert.Equal(ActorKind.Citizen, (await w.Db.TicketEvents.SingleAsync(x => x.Type == TicketEventType.AttachmentAdded)).ActorKind);
    }

    [Fact]
    public async Task An_oversized_photo_is_refused_and_nothing_is_left_on_disk()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.ProofPhoto,
                "big.jpg", "image/jpeg", Bytes((int)AttachmentService.MaxImageBytes + 1)));

        Assert.False(Directory.Exists(Path.Combine(_root, "uploads")));
        Assert.Empty(await w.Db.Attachments.ToListAsync());
    }

    [Fact]
    public async Task An_empty_file_is_refused()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.ProofPhoto, "a.jpg", "image/jpeg", Bytes(0)));
    }

    [Fact]
    public async Task Adding_a_file_tells_the_live_queue()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();
        var bus = w.Bus.Subscribe("test");

        await Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.ProofPhoto, "a.jpg", "image/jpeg", Bytes(5));

        Assert.Single(TestWorld.Drain(bus), e => e.Kind == "attachment" && e.TicketId == ticket.Id);
    }

    [Fact]
    public async Task A_file_whose_row_points_outside_uploads_is_never_served()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();
        var a = await Attachments(w).AddAsync(ticket.Id, w.Talati.Id, AttachmentKind.Photo, "a.jpg", "image/jpeg", Bytes(5));

        a.StoragePath = "../outside.txt";               // a corrupted or tampered row
        File.WriteAllText(Path.Combine(_root, "..", Path.GetFileName(_root) + "-outside.txt"), "x");
        await w.Db.SaveChangesAsync();

        Assert.Null(await Attachments(w).FindAsync(a.Id));
    }

    // ---------------------------------------------------------------- single-ticket scope

    [Fact]
    public async Task The_assigned_Talati_can_open_their_ticket()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        Assert.True(await new JurisdictionScope(w.Db).CanSeeAsync(ticket.Id, w.Talati));
    }

    [Fact]
    public async Task The_TDO_and_the_DDO_can_open_it_too()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();
        var scope = new JurisdictionScope(w.Db);

        Assert.True(await scope.CanSeeAsync(ticket.Id, w.Tdo));
        Assert.True(await scope.CanSeeAsync(ticket.Id, w.Ddo));
    }

    [Fact]
    public async Task An_officer_of_another_branch_cannot_open_it_by_guessing_the_id()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        // The construction officer sits in the same taluka but holds a different branch.
        Assert.False(await new JurisdictionScope(w.Db).CanSeeAsync(ticket.Id, w.ConstructionOfficer));
    }

    [Fact]
    public async Task A_TDO_of_another_taluka_cannot_open_it()
    {
        using var w = new TestWorld();
        var ticket = await w.FileWaterComplaintAsync();

        var otherTaluka = new Jurisdiction { Code = "T-OTHER", Level = JurisdictionLevel.Taluka, NameGu = "અન્ય", NameEn = "Other", ParentId = w.District.Id };
        var otherTdo = new Officer { Code = "TDO_OTH", NameGu = "x", NameEn = "x", Role = OfficerRole.Tdo, JurisdictionId = otherTaluka.Id };
        w.Db.AddRange(otherTaluka, otherTdo);
        await w.Db.SaveChangesAsync();

        Assert.False(await new JurisdictionScope(w.Db).CanSeeAsync(ticket.Id, otherTdo));
    }
}
