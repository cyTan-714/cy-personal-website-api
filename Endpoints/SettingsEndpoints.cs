using System.Security.Claims;
using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// Your tracker settings, as GET /api/settings sends them and PUT /api/settings takes them.
// WeeklyTarget is how many sessions a week you're aiming for. PUT can leave it out, and then it stays
// as it is, so a version of the site from before the weekly target can still save the other settings.
// SetUp: GET says whether you've saved the first-time setup; PUT with true marks it saved (the
// setup page sends it). Left out or false, nothing changes: setting up can't be undone.
// CoachNoteOn: GET says whether the weekly coach's note is on. PUT ignores it: the note has its own
// endpoint, PUT /api/settings/coach-note (Endpoints/CoachNoteEndpoints.cs).
// NotesOn: whether other members can leave notes on your sessions. PUT can leave it out, and then it
// stays as it is.
public record SettingsData(
    bool RestTimerOn,
    int RestSeconds,
    Visibility DefaultVisibility,
    decimal BarbellStep,
    decimal DumbbellStep,
    decimal MachineStep,
    int? WeeklyTarget = null,
    bool? SetUp = null,
    bool? CoachNoteOn = null,
    bool? NotesOn = null);

public static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var settingsRoutes = app.MapGroup("/api/settings").RequireAuthorization();

        // Your settings. The first visit also sets up your account (see TrackerSetup).
        settingsRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
            Results.Ok(ToData(await TrackerSetup.EnsureAsync(db, user.GetUserId()))));

        // Save all the settings at once, the way the settings screen does
        settingsRoutes.MapPut("/", async (SettingsData request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (request.RestSeconds is < 15 or > 600)
            {
                errors["restSeconds"] = ["Rest for 15 seconds to 10 minutes."];
            }
            if (!TrackerRules.IsValidStep(request.BarbellStep))
            {
                errors["barbellStep"] = [TrackerRules.StepMessage];
            }
            if (!TrackerRules.IsValidStep(request.DumbbellStep))
            {
                errors["dumbbellStep"] = [TrackerRules.StepMessage];
            }
            if (!TrackerRules.IsValidStep(request.MachineStep))
            {
                errors["machineStep"] = [TrackerRules.StepMessage];
            }
            // Left out (null), it isn't checked: "sometimes|integer|between:1,14" in Laravel
            if (request.WeeklyTarget is < 1 or > 14)
            {
                errors["weeklyTarget"] = ["Aim for 1 to 14 sessions a week."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var settings = await TrackerSetup.EnsureAsync(db, user.GetUserId());
            settings.RestTimerOn = request.RestTimerOn;
            settings.RestSeconds = request.RestSeconds;
            settings.DefaultVisibility = request.DefaultVisibility;
            settings.BarbellStep = request.BarbellStep;
            settings.DumbbellStep = request.DumbbellStep;
            settings.MachineStep = request.MachineStep;
            if (request.WeeklyTarget is int weeklyTarget)
            {
                settings.WeeklyTarget = weeklyTarget;
            }
            if (request.NotesOn is bool notesOn)
            {
                settings.NotesOff = !notesOn;
            }
            if (request.SetUp == true && settings.SetUpAt is null)
            {
                settings.SetUpAt = DateTime.UtcNow;
            }
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();

            return Results.Ok(ToData(settings));
        });

        return app;
    }

    private static SettingsData ToData(TrackerSettings settings) => new(
        settings.RestTimerOn,
        settings.RestSeconds,
        settings.DefaultVisibility,
        settings.BarbellStep,
        settings.DumbbellStep,
        settings.MachineStep,
        settings.WeeklyTarget,
        settings.SetUpAt is not null,
        settings.CoachNoteOn,
        !settings.NotesOff);
}
