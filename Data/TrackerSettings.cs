using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// Your tracker settings: one row per account in "tracker_settings", keyed by your user id.
// The values written here are the ones a new account starts with.
public class TrackerSettings
{
    public string UserId { get; set; } = "";

    // A countdown on screen after each set. No sound or alarm.
    public bool RestTimerOn { get; set; } = true;
    public int RestSeconds { get; set; } = 120;

    // Who sees a new session, unless you pick something else when you finish it. A new account starts
    // at Private ("Only me"), so nothing is shared until its owner chooses to share it.
    public Visibility DefaultVisibility { get; set; } = Visibility.Private;

    // How much the + kg button adds, by equipment
    [Precision(5, 2)]
    public decimal BarbellStep { get; set; } = 2.5m;

    [Precision(5, 2)]
    public decimal DumbbellStep { get; set; } = 2m;

    [Precision(5, 2)]
    public decimal MachineStep { get; set; } = 5m;

    // How many sessions a week you're aiming for, of any kind. The dashboard counts the weeks
    // in a row that reach it: your streak.
    public int WeeklyTarget { get; set; } = 3;

    // When you closed the welcome card on Home, or null while it's still yours to close. Saving
    // your first session hides it too, without a time here (the dashboard checks both).
    public DateTime? WelcomeDismissedAt { get; set; }

    // When you saved the first-time setup (sessions a week, who sees new sessions, rest timer), or
    // null if you haven't. It only ticks that step on the welcome card; the settings are above.
    public DateTime? SetUpAt { get; set; }

    // Whether other people see the first and last 200 m of your runs' and hikes' routes. Off to start
    // with: those ends are hidden, so a route that starts at home doesn't point at it (see
    // Data/RoutePrivacy.cs). It's "show" rather than "hide" so that false, the value a new column gets,
    // is the safe one; the API sends it to the site the other way round, as hideRouteEnds.
    public bool ShowRouteEnds { get; set; }

    // The weekly coach's note (Part 109): whether this member turned it on, and when they last answered
    // (Turn on, Not now, or the switch in Settings). Off and unanswered to start with, so nothing is sent
    // to the AI model until the member chooses to; null means Home still offers it.
    public bool CoachNoteOn { get; set; }

    public DateTime? CoachNoteAnsweredAt { get; set; }

    // The date of the newest "What's new" on the site this member has seen, or null for none. The site
    // shows its pop-up when it has news with a later date. Kept here, not on the phone, so it doesn't
    // show again on the member's computer. A new account starts at the day it's set up (TrackerSetup),
    // so new members don't get old news.
    public DateOnly? WhatsNewSeenOn { get; set; }

    // Whether this member switched off notes from others on their sessions (Data/SessionNote.cs). Stored
    // as "off" so that false, the value a new column gets, means on.
    public bool NotesOff { get; set; }

    // The newest note their mailbox has shown them, or null for none yet. Later ones count as new.
    public int? NotesSeenId { get; set; }

    // Always stored in UTC, like the times above
    public DateTime UpdatedAt { get; set; }

    // The step for an exercise that has no step of its own. Cable exercises use the
    // machine step; bodyweight and other exercises use the barbell step.
    public decimal StepFor(Equipment equipment) => equipment switch
    {
        Equipment.Dumbbell => DumbbellStep,
        Equipment.Machine or Equipment.Cable => MachineStep,
        _ => BarbellStep,
    };
}
