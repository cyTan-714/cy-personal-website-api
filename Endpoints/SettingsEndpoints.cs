using System.Security.Claims;
using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// Your tracker settings, as GET /api/settings sends them and PUT /api/settings takes them
public record SettingsData(
    bool RestTimerOn,
    int RestSeconds,
    Visibility DefaultVisibility,
    decimal BarbellStep,
    decimal DumbbellStep,
    decimal MachineStep);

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
        settings.MachineStep);
}
