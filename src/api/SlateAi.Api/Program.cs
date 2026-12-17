using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SlateAi.Api.Ai;
using SlateAi.Api.Curriculum;
using SlateAi.Api.Data;
using SlateAi.Api.Data.Seed;
using SlateAi.Api.Features.Admin;
using SlateAi.Api.Features.Attendance;
using SlateAi.Api.Features.Audio;
using SlateAi.Api.Features.Buddy;
using SlateAi.Api.Features.Auth;
using SlateAi.Api.Features.CatchUps;
using SlateAi.Api.Features.Children;
using SlateAi.Api.Features.Delivery;
using SlateAi.Api.Features.Demo;
using SlateAi.Api.Features.Docs;
using SlateAi.Api.Features.EveningMessages;
using SlateAi.Api.Features.Greeting;
using SlateAi.Api.Features.Health;
using SlateAi.Api.Features.Helpful;
using SlateAi.Api.Features.Holidays;
using SlateAi.Api.Features.Jobs;
using SlateAi.Api.Features.Ledger;
using SlateAi.Api.Features.LessonAudio;
using SlateAi.Api.Features.TodaysMessage;
using SlateAi.Api.Features.Lessons;
using SlateAi.Api.Features.Parent;
using SlateAi.Api.Features.SinceYesterday;
using SlateAi.Api.Features.Spa;
using SlateAi.Api.Features.Stars;
using SlateAi.Api.Features.Curricula;
using SlateAi.Api.Features.TextbookImport;
using SlateAi.Api.Features.Week;
using SlateAi.Api.Features.WeeklyStar;
using SlateAi.Api.Features.WhatsAppChat;
using SlateAi.Api.Features.LessonContents;
using SlateAi.Api.Features.LessonLinks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.Section));
builder.Services.Configure<BuildInfoOptions>(builder.Configuration.GetSection(BuildInfoOptions.Section));
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection(DemoOptions.Section));

// Resolve the connection string lazily so test hosts can override configuration.
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(
        sp.GetRequiredService<IConfiguration>().GetConnectionString("Db")
        ?? throw new InvalidOperationException("ConnectionStrings:Db is not configured.")));

// The real clock, except in a demo request acting as a chosen past day (T-134, D-120).
builder.Services.AddSingleton<TimeProvider>(new SchoolDateClock(TimeProvider.System));
builder.Services.AddSingleton<DemoClass>();
builder.Services.AddSingleton<SchoolDateSwitch>();
builder.Services.AddScoped<ISchoolDateSwitchStore, SchoolDateSwitchStore>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddCurriculum(builder.Configuration);
builder.Services.AddAi(builder.Configuration);
builder.Services.AddAuth();
builder.Services.AddGreeting();
builder.Services.AddAttendance(builder.Configuration);
builder.Services.AddLedger();
builder.Services.AddLessons();
builder.Services.AddEveningMessages(builder.Configuration);
builder.Services.AddWeeklyStar(builder.Configuration);
builder.Services.AddCatchUps(builder.Configuration);
builder.Services.AddDelivery(builder.Configuration);
builder.Services.AddWhatsAppChat();
builder.Services.AddAudio();
builder.Services.AddLessonAudio();
builder.Services.AddTodaysMessage();
builder.Services.AddParent();
builder.Services.AddChildren();
builder.Services.AddBuddyCards();
builder.Services.AddWeek();
builder.Services.AddHelpful();
builder.Services.AddSinceYesterday();
builder.Services.AddDemo();
builder.Services.AddAdmin();
builder.Services.AddLessonLinks();
builder.Services.AddLessonContents();
builder.Services.AddTextbookImports();
builder.Services.AddCurriculumAdmin();
builder.Services.AddAdminChildren();
builder.Services.AddAdminApprovals();
builder.Services.AddAdminAiCallLog();
builder.Services.AddJobs(builder.Configuration);
builder.Services.AddHolidays();
builder.Services.AddAdminTeachers();
builder.Services.AddAdminClasses();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
builder.Services.AddApiDocs(builder.Configuration);

var app = builder.Build();

app.LoadCurriculum();
app.CheckAiSetup();

await app.InitialiseDatabaseAsync(app.Lifetime.ApplicationStopping);

app.UseAuthentication();
app.UseSchoolDate();
app.UseAuthorization();
app.UseAdminGuard();

app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapAttendanceEndpoints();
app.MapLedgerEndpoints();
app.MapLessonEndpoints();
app.MapEveningMessageEndpoints();
app.MapWeeklyStarEndpoints();
app.MapCatchUpEndpoints();
app.MapCatchUpApprovalEndpoints();
app.MapAudioEndpoints();
app.MapLessonAudioEndpoints();
app.MapTodaysMessageEndpoints();
app.MapGreetingEndpoints();
app.MapParentEndpoints();
app.MapChildEndpoints();
app.MapBuddyEndpoints();
app.MapWeekEndpoints();
app.MapSinceYesterdayEndpoints();
app.MapDemoEndpoints();
app.MapAdminEndpoints();
app.MapDeliveryEndpoints();
app.MapWhatsAppChatEndpoints();
app.MapApiDocs();
app.MapSpa();

await app.RunAsync();

public partial class Program;
