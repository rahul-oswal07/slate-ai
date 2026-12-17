using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SlateAi.Api.Data.Entities;

namespace SlateAi.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<Class> Classes => Set<Class>();
    public DbSet<ClassTeacher> ClassTeachers => Set<ClassTeacher>();
    public DbSet<Child> Children => Set<Child>();
    public DbSet<Attendance> Attendance => Set<Attendance>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonFeedback> LessonFeedback => Set<LessonFeedback>();
    public DbSet<ProcessedRequest> ProcessedRequests => Set<ProcessedRequest>();
    public DbSet<AiCall> AiCalls => Set<AiCall>();
    public DbSet<MessageTemplate> MessageTemplates => Set<MessageTemplate>();
    public DbSet<EveningMessage> EveningMessages => Set<EveningMessage>();
    public DbSet<CatchUpPackage> CatchUpPackages => Set<CatchUpPackage>();
    public DbSet<CatchUpAssignment> CatchUpAssignments => Set<CatchUpAssignment>();
    public DbSet<AudioClip> AudioClips => Set<AudioClip>();
    public DbSet<LessonAudio> LessonAudios => Set<LessonAudio>();
    public DbSet<TodaysMessage> TodaysMessages => Set<TodaysMessage>();
    public DbSet<CheckResponse> CheckResponses => Set<CheckResponse>();
    public DbSet<AbsenceReason> AbsenceReasons => Set<AbsenceReason>();
    public DbSet<BuddyCard> BuddyCards => Set<BuddyCard>();
    public DbSet<PacingDecision> PacingDecisions => Set<PacingDecision>();
    public DbSet<ParentDelivery> ParentDeliveries => Set<ParentDelivery>();
    public DbSet<WeeklyStarMessage> WeeklyStarMessages => Set<WeeklyStarMessage>();
    public DbSet<WeeklyStarApproval> WeeklyStarApprovals => Set<WeeklyStarApproval>();
    public DbSet<LessonLink> LessonLinks => Set<LessonLink>();
    public DbSet<LessonContent> LessonContents => Set<LessonContent>();
    public DbSet<StoredCurriculum> Curricula => Set<StoredCurriculum>();
    public DbSet<StoredCurriculumLesson> CurriculumLessons => Set<StoredCurriculumLesson>();
    public DbSet<CurriculumImport> CurriculumImports => Set<CurriculumImport>();
    public DbSet<CurriculumImportFile> CurriculumImportFiles => Set<CurriculumImportFile>();
    public DbSet<CurriculumImportStep> CurriculumImportSteps => Set<CurriculumImportStep>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<SendAlert> SendAlerts => Set<SendAlert>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Teacher>(e =>
        {
            e.Property(t => t.DisplayName).HasMaxLength(100);
            e.Property(t => t.Phone).HasMaxLength(20);
            e.Property(t => t.PinHash).HasMaxLength(200);
            e.HasIndex(t => t.Phone).IsUnique();
            e.Property(t => t.GreetingAudioUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<Class>(e =>
        {
            e.Property(c => c.Medium).HasMaxLength(5);
            e.Property(c => c.Name).HasMaxLength(20).HasDefaultValue("");
            e.HasOne<Teacher>().WithMany().HasForeignKey(c => c.TeacherId);
            // A curriculum a class follows can't be deleted (T-145); null = the built-in one.
            e.HasOne<StoredCurriculum>().WithMany().HasForeignKey(c => c.CurriculumId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Holiday>(e =>
        {
            e.Property(h => h.Name).HasMaxLength(60);
            e.HasIndex(h => h.From);
            e.ToTable(t => t.HasCheckConstraint("CK_Holidays_Range", "\"To\" >= \"From\""));
        });

        modelBuilder.Entity<JobRun>(e =>
        {
            e.HasKey(j => j.Job);
            e.Property(j => j.Job).HasMaxLength(40);
        });

        modelBuilder.Entity<SendAlert>(e =>
        {
            e.HasKey(a => new { a.Date, a.Kind }); // one per evening and kind (T-201)
            e.Property(a => a.Kind).HasMaxLength(20);
            e.Property(a => a.Error).HasMaxLength(40);
        });

        modelBuilder.Entity<StoredCurriculum>(e =>
        {
            e.ToTable("Curricula");
            e.Property(c => c.Title).HasMaxLength(200);
            e.Property(c => c.Subject).HasMaxLength(50);
            e.Property(c => c.Medium).HasMaxLength(5);
            e.Property(c => c.Status).HasMaxLength(20);
            e.Property(c => c.Chapters).HasColumnType("jsonb");
            e.Property(c => c.Version).HasDefaultValue(1);
            e.HasIndex(c => new { c.RootId, c.Version }).IsUnique(); // one version 2 per family (T-161)
        });

        modelBuilder.Entity<StoredCurriculumLesson>(e =>
        {
            e.ToTable("CurriculumLessons");
            e.HasKey(l => new { l.CurriculumId, l.CompetencyId }); // IDs are unique within a curriculum
            e.Property(l => l.CompetencyId).HasMaxLength(100);
            e.Property(l => l.Competency).HasColumnType("jsonb");
            e.Property(l => l.ReviewStatus).HasMaxLength(20).HasDefaultValue(CurriculumReviewStatuses.Reviewed);
            e.Property(l => l.Extras).HasColumnType("jsonb");
            e.HasOne<StoredCurriculum>().WithMany().HasForeignKey(l => l.CurriculumId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CurriculumImport>(e =>
        {
            e.Property(i => i.Title).HasMaxLength(200);
            e.Property(i => i.Subject).HasMaxLength(50);
            e.Property(i => i.Medium).HasMaxLength(5);
            e.Property(i => i.Book).HasMaxLength(20);
            e.Property(i => i.Status).HasMaxLength(20);
            e.Property(i => i.Stage).HasMaxLength(20);
            e.Property(i => i.Error).HasMaxLength(200);
            e.HasIndex(i => i.ClientRequestId).IsUnique(); // a replayed upload finds its import (T-146)
            // The draft outlives a discarded import only if published (T-147); otherwise discard deletes both in code.
            e.HasOne<StoredCurriculum>().WithMany().HasForeignKey(i => i.CurriculumId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CurriculumImportFile>(e =>
        {
            e.HasKey(f => f.ImportId);
            e.HasOne<CurriculumImport>().WithOne().HasForeignKey<CurriculumImportFile>(f => f.ImportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CurriculumImportStep>(e =>
        {
            e.HasKey(s => new { s.ImportId, s.Key });
            e.Property(s => s.Key).HasMaxLength(50);
            e.Property(s => s.Result).HasColumnType("jsonb");
            e.HasOne<CurriculumImport>().WithMany().HasForeignKey(s => s.ImportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClassTeacher>(e =>
        {
            e.HasKey(c => new { c.ClassId, c.TeacherId });
            e.HasOne<Class>().WithMany().HasForeignKey(c => c.ClassId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Teacher>().WithMany().HasForeignKey(c => c.TeacherId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => c.TeacherId);
        });

        modelBuilder.Entity<Child>(e =>
        {
            e.Property(c => c.FirstName).HasMaxLength(50);
            e.Property(c => c.HomeLanguage).HasMaxLength(5);
            e.Property(c => c.ParentPhone).HasMaxLength(20);
            e.Property(c => c.ParentPhone2).HasMaxLength(20);
            e.Property(c => c.Consent).HasMaxLength(10).HasDefaultValue("no");
            e.HasOne<Class>().WithMany().HasForeignKey(c => c.ClassId);
            e.HasOne<Teacher>().WithMany().HasForeignKey(c => c.ConsentChangedBy).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(c => new { c.ClassId, c.RollNo }).IsUnique();
        });

        modelBuilder.Entity<Attendance>(e =>
        {
            e.HasKey(a => new { a.ClassId, a.Date, a.ChildId });
            e.Property(a => a.Source).HasMaxLength(10).HasDefaultValue("manual");
            e.HasOne<Class>().WithMany().HasForeignKey(a => a.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(a => a.ChildId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Lesson>(e =>
        {
            e.Property(l => l.Source).HasMaxLength(10);
            e.Property(l => l.Status).HasMaxLength(20);
            e.HasOne<Class>().WithMany().HasForeignKey(l => l.ClassId);
            e.HasIndex(l => new { l.ClassId, l.Date }).IsUnique(); // one lesson record per day (D-55)
        });

        modelBuilder.Entity<LessonFeedback>(e =>
        {
            e.ToTable("LessonFeedback");
            e.Property(f => f.MatchStatus).HasMaxLength(20);
            e.Property(f => f.ConfirmedVia).HasMaxLength(10);
            e.Property(f => f.Outcome).HasMaxLength(10);
            e.HasOne<Class>().WithMany().HasForeignKey(f => f.ClassId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(f => f.CreatedAt);
        });

        modelBuilder.Entity<LessonLink>(e =>
        {
            e.HasKey(l => new { l.CurriculumId, l.CompetencyId }); // one link per lesson of a curriculum (D-106, T-147)
            e.Property(l => l.CompetencyId).HasMaxLength(100);
            e.Property(l => l.Url).HasMaxLength(Features.LessonLinks.LessonLinkRules.MaxLength);
        });

        modelBuilder.Entity<LessonContent>(e =>
        {
            e.HasKey(l => new { l.CurriculumId, l.CompetencyId }); // one description per lesson of a curriculum (D-123, T-147)
            e.Property(l => l.CompetencyId).HasMaxLength(100);
            e.Property(l => l.Description).HasMaxLength(Features.LessonContents.LessonContentRules.MaxDescription);
            e.Property(l => l.Source).HasMaxLength(10);
        });

        modelBuilder.Entity<AppSetting>(e =>
        {
            e.HasKey(s => s.Key);
            e.Property(s => s.Key).HasMaxLength(100);
            e.Property(s => s.Value).HasMaxLength(200);
        });

        modelBuilder.Entity<ProcessedRequest>(e =>
        {
            e.HasKey(r => r.ClientRequestId);
            e.Property(r => r.Endpoint).HasMaxLength(100);
        });

        modelBuilder.Entity<AiCall>(e =>
        {
            e.Property(c => c.Purpose).HasMaxLength(50);
            e.Property(c => c.Model).HasMaxLength(100);
            e.Property(c => c.Verdict).HasMaxLength(100);
            e.Property(c => c.Error).HasMaxLength(300);
            e.HasIndex(c => c.CreatedAt);
        });

        modelBuilder.Entity<MessageTemplate>(e =>
        {
            e.Property(t => t.Language).HasMaxLength(5);
            e.Property(t => t.Version).HasMaxLength(20);
            e.Property(t => t.Text).HasMaxLength(1000);
            e.Property(t => t.PageFormat).HasMaxLength(100);
            e.Property(t => t.PageFormatNoPart).HasMaxLength(100);
            e.Property(t => t.Status).HasMaxLength(10);
            e.HasOne<Class>().WithMany().HasForeignKey(t => t.ClassId);
            e.HasOne<Teacher>().WithMany().HasForeignKey(t => t.ApprovedByTeacherId);
            e.HasIndex(t => new { t.ClassId, t.Language }).IsUnique();
        });

        modelBuilder.Entity<EveningMessage>(e =>
        {
            e.Property(m => m.Language).HasMaxLength(5);
            e.Property(m => m.SlotValues).HasColumnType("jsonb");
            e.Property(m => m.Token).HasMaxLength(30);
            e.HasOne<Class>().WithMany().HasForeignKey(m => m.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(m => m.ChildId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MessageTemplate>().WithMany().HasForeignKey(m => m.TemplateId);
            e.HasOne<Lesson>().WithMany().HasForeignKey(m => m.LessonId);
            e.HasOne<LessonAudio>().WithMany().HasForeignKey(m => m.LessonAudioId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<TodaysMessage>().WithMany().HasForeignKey(m => m.TodaysMessageId).OnDelete(DeleteBehavior.SetNull);
            // ">", "<" or "=", or a sum's chosen number up to 999 (D-116).
            e.Property(m => m.PictureFirst).HasMaxLength(3);
            e.Property(m => m.PictureSecond).HasMaxLength(3);
            e.Property(m => m.HelpChoice).HasMaxLength(20);
            e.HasIndex(m => new { m.ChildId, m.Date }).IsUnique(); // one message per child per day: the send is idempotent
            e.HasIndex(m => m.Token).IsUnique();
            e.HasIndex(m => new { m.ClassId, m.Date });
        });

        modelBuilder.Entity<CatchUpPackage>(e =>
        {
            e.Property(p => p.TargetKey).HasMaxLength(100);
            e.Property(p => p.Language).HasMaxLength(5);
            e.Property(p => p.Status).HasMaxLength(20);
            e.Property(p => p.Hint).HasMaxLength(20);
            e.Property(p => p.Verdict).HasMaxLength(100);
            e.Property(p => p.Activity).HasColumnType("jsonb");
            e.Property(p => p.CheckItem).HasColumnType("jsonb");
            e.Property(p => p.Review).HasColumnType("jsonb");
            e.Property(p => p.AudioSegments).HasColumnType("jsonb");
            e.Property(p => p.AudioUrl).HasMaxLength(500);
            e.Property(p => p.VideoUrl).HasMaxLength(500);
            e.HasOne<Class>().WithMany().HasForeignKey(p => p.ClassId);
            e.HasOne<Teacher>().WithMany().HasForeignKey(p => p.ApprovedByTeacherId);
            e.HasIndex(p => new { p.ClassId, p.WeekOf, p.Language, p.TargetKey }).IsUnique();
        });

        modelBuilder.Entity<CatchUpAssignment>(e =>
        {
            e.Property(a => a.CompressionRationale).HasColumnType("jsonb");
            e.Property(a => a.Token).HasMaxLength(30);
            e.Property(a => a.HelpChoice).HasMaxLength(20);
            e.HasOne<Class>().WithMany().HasForeignKey(a => a.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(a => a.ChildId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CatchUpPackage>().WithMany().HasForeignKey(a => a.PackageId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => new { a.ChildId, a.WeekOf }).IsUnique(); // one catch-up per child per week
            e.HasIndex(a => a.Token).IsUnique();
            e.HasIndex(a => new { a.ClassId, a.WeekOf });
        });

        modelBuilder.Entity<CheckResponse>(e =>
        {
            e.HasKey(r => r.AssignmentId); // one row per assignment: the latest of at most two submits (D-108)
            e.Property(r => r.Attempts).HasDefaultValue(1);
            e.Property(r => r.Outcome).HasMaxLength(20);
            e.HasOne<CatchUpAssignment>().WithOne().HasForeignKey<CheckResponse>(r => r.AssignmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ParentDelivery>(e =>
        {
            e.Property(d => d.Status).HasMaxLength(10);
            e.Property(d => d.Channel).HasMaxLength(10);
            e.Property(d => d.ProviderMessageId).HasMaxLength(100);
            e.Property(d => d.LastError).HasMaxLength(40);
            e.Property(d => d.Price).HasPrecision(10, 4);
            e.HasOne<Class>().WithMany().HasForeignKey(d => d.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(d => d.ChildId).OnDelete(DeleteBehavior.Cascade);
            // A message has one delivery per family number (T-140, D-122), so these are one-to-many.
            e.HasOne<EveningMessage>().WithMany().HasForeignKey(d => d.EveningMessageId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CatchUpAssignment>().WithMany().HasForeignKey(d => d.CatchUpAssignmentId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WeeklyStarMessage>().WithMany().HasForeignKey(d => d.WeeklyStarMessageId)
                .OnDelete(DeleteBehavior.Cascade);
            // One delivery per message and number: a repeated send queues nothing new.
            e.Property(d => d.Recipient).HasDefaultValue((short)1);
            e.HasIndex(d => new { d.EveningMessageId, d.Recipient }).IsUnique();
            e.HasIndex(d => new { d.CatchUpAssignmentId, d.Recipient }).IsUnique();
            e.HasIndex(d => new { d.WeeklyStarMessageId, d.Recipient }).IsUnique();
            e.HasIndex(d => d.Status); // the dispatcher reads pending rows
            e.HasIndex(d => d.ProviderMessageId); // Meta's status events find their row by it (T-200)
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ParentDeliveries_OneSource",
                "(CASE WHEN \"EveningMessageId\" IS NULL THEN 0 ELSE 1 END + CASE WHEN \"CatchUpAssignmentId\" IS NULL THEN 0 ELSE 1 END" +
                " + CASE WHEN \"WeeklyStarMessageId\" IS NULL THEN 0 ELSE 1 END) = 1"));
        });

        modelBuilder.Entity<WeeklyStarMessage>(e =>
        {
            e.Property(m => m.Language).HasMaxLength(5);
            e.Property(m => m.Version).HasMaxLength(20);
            e.Property(m => m.MessageText).HasMaxLength(500);
            e.Property(m => m.BadgeText).HasMaxLength(500);
            e.Property(m => m.Token).HasMaxLength(30);
            e.HasOne<Class>().WithMany().HasForeignKey(m => m.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(m => m.ChildId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(m => new { m.ChildId, m.WeekOf }).IsUnique(); // one star message per child per week
            e.HasIndex(m => m.Token).IsUnique();
            e.HasIndex(m => new { m.ClassId, m.WeekOf });
        });

        modelBuilder.Entity<WeeklyStarApproval>(e =>
        {
            e.HasKey(a => a.ClassId);
            e.Property(a => a.Version).HasMaxLength(20);
            e.HasOne<Class>().WithOne().HasForeignKey<WeeklyStarApproval>(a => a.ClassId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Teacher>().WithMany().HasForeignKey(a => a.ApprovedByTeacherId);
        });

        modelBuilder.Entity<AbsenceReason>(e =>
        {
            e.Property(r => r.Category).HasMaxLength(20);
            e.HasOne<Class>().WithMany().HasForeignKey(r => r.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(r => r.ChildId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(r => new { r.ChildId, r.Date }).IsUnique(); // one reason per absent day
            e.HasIndex(r => new { r.ClassId, r.Date }); // T6 counts per week
        });

        modelBuilder.Entity<BuddyCard>(e =>
        {
            e.HasOne<Class>().WithMany().HasForeignKey(c => c.ClassId);
            e.HasOne<Child>().WithMany().HasForeignKey(c => c.ChildId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.ChildId, c.Date }).IsUnique(); // one card per child per return day
            e.HasIndex(c => new { c.ClassId, c.Date });
        });

        modelBuilder.Entity<PacingDecision>(e =>
        {
            e.Property(d => d.Decision).HasMaxLength(10);
            e.HasOne<Class>().WithMany().HasForeignKey(d => d.ClassId);
            e.HasOne<Lesson>().WithMany().HasForeignKey(d => d.LessonId);
            e.HasIndex(d => new { d.ClassId, d.WeekOf }).IsUnique(); // one decision per class per week
        });

        modelBuilder.Entity<LessonAudio>(e =>
        {
            e.Property(l => l.Language).HasMaxLength(5);
            e.Property(l => l.Status).HasMaxLength(12);
            e.Property(l => l.Verdict).HasMaxLength(60);
            e.HasOne<Class>().WithMany().HasForeignKey(l => l.ClassId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AudioClip>().WithMany().HasForeignKey(l => l.ClipId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<AudioClip>().WithMany().HasForeignKey(l => l.ApprovedClipId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(l => new { l.ClassId, l.Date, l.Language }).IsUnique(); // one per class, day and language
        });

        modelBuilder.Entity<TodaysMessage>(e =>
        {
            e.Property(t => t.Status).HasMaxLength(12);
            e.Property(t => t.Verdict).HasMaxLength(60);
            e.Property(t => t.Sections).HasColumnType("jsonb");
            e.HasOne<Class>().WithMany().HasForeignKey(t => t.ClassId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Teacher>().WithMany().HasForeignKey(t => t.ApprovedByTeacherId);
            e.HasIndex(t => new { t.ClassId, t.Date }).IsUnique(); // one per class per day
        });

        modelBuilder.Entity<AudioClip>(e =>
        {
            e.Property(c => c.Kind).HasMaxLength(20);
            e.Property(c => c.Language).HasMaxLength(5);
            e.Property(c => c.TextHash).HasMaxLength(64);
            e.Property(c => c.ContentType).HasMaxLength(50);
            e.HasOne<CatchUpPackage>().WithMany().HasForeignKey(c => c.PackageId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.Kind, c.Language, c.TextHash }).IsUnique().HasFilter("\"TextHash\" IS NOT NULL");
            e.HasIndex(c => c.PackageId);
            e.HasOne<Teacher>().WithMany().HasForeignKey(c => c.TeacherId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => c.TeacherId);
        });
    }
}
