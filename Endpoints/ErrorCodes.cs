using System.Text.RegularExpressions;

namespace CyPersonalWebsite.Api.Endpoints;

// A code for an error message, and the values that were filled into it ("There's already an exercise
// called Sled push." is exerciseNameTaken with name: Sled push)
public record ErrorCode(string Code, Dictionary<string, string>? Args);

// Every error the site can show has a code next to its English text, so the site can show it in the
// member's language (Part 75 of v4). The English stays exactly as before, so older sites keep working.
//
// Problem replies get "code" (and "args" when the message has values in it); validation replies get
// "codes", shaped like "errors", with a code (or null) for each message:
//   { "detail": "Wrong email or password.", "code": "wrongEmailOrPassword" }
//   { "errors": { "Name": ["Give the workout a name of up to 60 characters."] },
//     "codes": { "Name": [{ "code": "workoutName", "args": null }] } }
//
// Nothing at the endpoints changes: Program.cs runs Add on every problem reply, through
// AddProblemDetails, a bit like a Laravel exception handler's render() adding a field to every error.
// The list below matches the messages by their English text, so when you change a message, change its
// line here too (a {name} stands for a value filled in). Identity's own messages are here as well.
public static class ErrorCodes
{
    private sealed record Message(string Code, Regex Pattern);

    // The more specific message first, where one starts like another (a place with a branch)
    private static readonly Message[] All = new (string Code, string English)[]
    {
        new("signUpClosed", "Sign-up is closed."),
        new("howYouKnowMeMissing", "Say how you know me, so I can let you in."),
        new("howYouKnowMeLength", "Keep it under {max} characters."),
        new("tooManyWrongPasswords", "Too many wrong passwords. Try again in a few minutes."),
        new("emailNotConfirmed", "Confirm your email address first: open the link in the email we sent you."),
        new("wrongEmailOrPassword", "Wrong email or password."),
        new("confirmLinkInvalid", "This link has expired or isn't valid. Sign in to get a new one."),
        new("resetLinkInvalid", "This link has expired or has already been used. Ask for a new one."),
        new("passwordTooShort", "Passwords must be at least {min} characters."),
        new("emailInvalid", "Email '{email}' is invalid."),
        new("userNameInvalid", "Username '{name}' is invalid, can only contain letters or digits."),
        new("displayNameLength", "Keep your name to {max} characters or fewer."),
        new("displayNameAt", "Leave out the @: other people see your name, so it can't be an email address."),
        new("displayNameChars", "Use letters, numbers, spaces and punctuation only."),
        new("handleTaken", "That handle is taken. Try another."),
        new("handleLength", "Use {min} to {max} characters."),
        new("handleChars", "Use only letters, numbers and _."),
        new("handleFromEmail", "That's the start of your email address. Everyone sees your handle, so pick something else."),
        new("avatarInvalid", "Pick one of the pictures and colours shown."),
        new("workoutCover", "Pick one of the covers shown."),
        new("uploadPhotoFirst", "Upload a photo first."),
        new("photoTooBig", "Keep the photo under {kb} KB."),
        new("photoType", "Use a WebP, JPEG or PNG picture."),
        new("pushEndpointInvalid", "That isn't a notification address this site can use."),
        new("pushKeysInvalid", "The phone's notification keys are missing or not valid."),
        new("languageInvalid", "Use en or zh."),
        new("accentColourInvalid", "Pick one of the colours shown."),
        new("coachNoteOff", "Turn on the coach's note first."),
        new("coachRewriteLimit", "You can write it again {count} times a day. Try again tomorrow."),
        new("coachNoteFailed", "Couldn't write a new note just now. Try again later."),
        new("approveFailed", "Couldn't approve this account. Try again."),
        new("alreadyApproved", "This account is already approved."),
        new("deleteAccountFailed", "Couldn't delete this account. Try again."),
        new("builtInExercise", "Built-in exercises can't be changed, but you can give one its own weight step."),
        new("exerciseName", "Give the exercise a name of up to 60 characters."),
        new("exerciseNameTaken", "There's already an exercise called {name}."),
        new("weightStep", "Use a step from 0.25 to 50 kg, with up to 2 decimal places."),
        new("workoutOrder", "List each of your workouts exactly once."),
        new("workoutName", "Give the workout a name of up to 60 characters."),
        new("workoutExerciseCount", "Add between 1 and 30 exercises."),
        new("workoutExerciseTwice", "Each exercise can only be in a workout once."),
        new("exerciseMissing", "One of the exercises doesn't exist."),
        new("sessionTypeFilter", "Use gym, bouldering, run, hike, activity or trained, or leave type out for every session."),
        new("sportFilter", "Use badminton, swimming, muayThai, cycling, yoga or other, or leave sport out."),
        new("searchLength", "Search with {max} characters or fewer."),
        new("searchNames", "Send {max} exercise names or fewer."),
        new("islandHouse", "Pick a house."),
        new("roomWall", "Pick a wall colour."),
        new("roomThing", "That doesn't fit there. Pick something else."),
        new("timeZoneUnknown", "Use a time zone's name, such as Asia/Kuala_Lumpur, or leave zone out."),
        new("sessionClientId", "The session needs the id the phone gave it."),
        new("sessionTitle", "Give the session a title of up to 60 characters."),
        new("sessionStart", "Check the start time."),
        new("sessionLength", "A session ends after it starts, and lasts {hours} hours at most."),
        new("sessionNote", "Keep the note to 1,000 characters."),
        new("noteLength", "Keep the note to 500 characters."),
        new("sessionExerciseCount", "A session has between 1 and 30 exercises."),
        new("sessionExerciseTwice", "Each exercise can only be in a session once."),
        new("setCount", "An exercise has between 1 and 30 sets."),
        new("setWeight", "Use a weight from 0 to 1,000 kg, with up to 2 decimal places."),
        new("setReps", "A done set needs 1 to 500 reps."),
        new("noSetDone", "Tick off at least one set before saving."),
        new("boulderingShape", "A bouldering session has climbs, not a workout or exercises."),
        new("placeOnlyBouldering", "Only a bouldering session has a place and climbs."),
        new("placeMissing", "Choose the place you climbed at."),
        new("placeNotFound", "That place doesn't exist."),
        new("problemCount", "A session has between 1 and 100 problems."),
        new("gradeInvalid", "Pick a grade from the session's grade system."),
        new("attemptsRange", "A problem takes 1 to 100 attempts."),
        new("onFootShape", "A run or a hike has a distance, not a workout, exercises, a place or climbs."),
        new("distanceOnlyOnFoot", "Only a run or a hike has a distance and a climb."),
        new("distanceRange", "Give the distance, from 0.01 to 200 km."),
        new("durationMissing", "Say how long it took."),
        new("climbRange", "Use a climb from 0 to 10,000 m, or leave it out."),
        new("tooFast", "That's faster than 30 km/h. Check the distance and the time."),
        // After tooFast, which has its own code for 30 km/h
        new("activityTooFast", "That's faster than {max} km/h. Check the distance and the time."),
        new("activityShape", "An activity has a sport and its details, not a workout, exercises, a place or climbs."),
        new("activityOnly", "Only an activity has a sport, an effort and details."),
        new("activityMissing", "Choose the activity."),
        new("activityNotFound", "That activity doesn't exist."),
        new("activityDistance", "Use a distance from 0.01 to {max} km, or leave it out."),
        new("badmintonFormat", "Choose singles, doubles or mixed."),
        new("badmintonGames", "Add up to 20 games."),
        new("badmintonScore", "A score is from 0 to 99."),
        new("swimPool", "Choose the pool or open water."),
        new("swimLaps", "Use 1 to 1,000 laps, or leave them out."),
        new("muayThaiWork", "Pick at least one thing you did."),
        new("muayThaiRounds", "Use 1 to 50 rounds, or leave them out."),
        new("muayThaiMinutes", "A round is 1 to 30 minutes."),
        new("ridePlace", "Choose outdoors or an indoor bike."),
        new("yogaStyle", "Choose the style of yoga."),
        new("ownActivityName", "Give the activity a name of up to 40 characters."),
        new("ownActivityTaken", "There's already an activity called {name}."),
        new("ownActivitiesMax", "You can have up to {max} activities of your own. Take one off your list to add another."),
        new("trainedDayTaken", "That day already has a session."),
        new("trainedNoEdit", "There's nothing to change here. Log the session itself, and it takes this one's place."),
        new("trainedButton", "Save this one with the I trained today button."),
        new("routeOnlyOnFoot", "Only a run or a hike has a route."),
        new("routeAfterEnd", "The route goes on after the session's end time."),
        new("routePoints", "A route has between 2 and {max} points."),
        new("routePoint", "Each point is [latitude, longitude, height, seconds], with a real place."),
        new("routeHeight", "A height is from -500 to 9,000 m."),
        new("routeTimes", "The times go forward, from 0 up to 24 hours after the start."),
        new("routeHeightsAll", "Give every point a height, or none."),
        new("routeTimesAll", "Give every point a time, or none."),
        new("commentLength", "Write a comment of up to 1,000 characters."),
        new("commentsMax", "A session can have up to 100 comments."),
        new("noteText", "Write a note of up to {max} characters."),
        new("notesMax", "A session can have up to {max} notes."),
        new("notesOff", "Notes are switched off for this session."),
        new("noteShareFirst", "Share this session first, so others can read your note."),
        new("ownKudos", "You can't give kudos to your own session."),
        new("zoneName", "Give the zone a name of up to 40 characters."),
        new("zonePlace", "Pick a place on the map."),
        new("zoneRadius", "A zone is 200, 500 or 1,000 m across the middle to the edge."),
        new("zonesMax", "You can have up to {max} zones. Delete one to add another."),
        new("placeName", "Give the place a name of up to 60 characters."),
        new("placeBranch", "Keep the branch to 60 characters."),
        new("placeArea", "Add the city or area, in up to 60 characters."),
        new("placeGrading", "Choose how the walls are graded."),
        new("placeUrl", "Use a full web address of up to 300 characters, starting with https://."),
        new("placeNameBranchTaken", "There's already a place called {name}, {branch}."),
        new("placeNameTaken", "There's already a place called {name}."),
        new("builtInPlace", "Built-in places can't be changed."),
        new("notYourPlace", "Only the person who added a place can change it."),
        new("reviewStars", "Give 1 to 5 stars."),
        new("reviewLength", "Keep the review to 1,000 characters."),
        new("restRange", "Rest for 15 seconds to 10 minutes."),
        new("weeklyTargetRange", "Aim for 1 to 14 sessions a week."),
        new("bodyWeight", "Use a weight from 20 to 300 kg, with up to 1 decimal place."),
        new("weighInDay", "Pick a day from 2020 up to today."),
        new("goalNeedsWeighIn", "Log your weight first, so the goal has a starting point."),
        new("goalDirection", "Pick gain, lose or keep."),
        new("goalTarget", "Use a target from 20 to 300 kg, with up to 1 decimal place."),
        new("goalGainBelow", "To gain, pick a target above your current weight."),
        new("goalLoseAbove", "To lose, pick a target below your current weight."),
        new("goalDate", "Pick a date after today, within the next 10 years."),
    }.Select(m => new Message(m.Code, ToPattern(m.English))).ToArray();

    // "There's already an exercise called {name}." becomes ^There's\ already\ an\ exercise\ called\ (?<name>.+?)\.$
    private static Regex ToPattern(string english)
    {
        var parts = Regex.Split(english, @"(\{\w+\})");
        var pattern = string.Concat(parts.Select(part =>
            part.Length > 2 && part[0] == '{' && part[^1] == '}' ? $"(?<{part[1..^1]}>.+?)" : Regex.Escape(part)));
        return new Regex($"^{pattern}$", RegexOptions.CultureInvariant);
    }

    // The code for a message, with the values in it; null for a message that isn't in the list
    public static ErrorCode? Find(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }
        foreach (var message in All)
        {
            var match = message.Pattern.Match(text);
            if (!match.Success)
            {
                continue;
            }
            var args = match.Groups.Cast<Group>()
                .Where(group => group.Name != "0")
                .ToDictionary(group => group.Name, group => group.Value);
            return new ErrorCode(message.Code, args.Count > 0 ? args : null);
        }
        return null;
    }

    // Adds the codes to a problem reply on its way out (AddProblemDetails in Program.cs)
    public static void Add(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;

        // A reply that already has a code of its own (emailNotConfirmed) keeps it
        if (!problem.Extensions.ContainsKey("code") && Find(problem.Detail) is { } found)
        {
            problem.Extensions["code"] = found.Code;
            if (found.Args is not null)
            {
                problem.Extensions["args"] = found.Args;
            }
        }

        if (problem is HttpValidationProblemDetails validation && validation.Errors.Count > 0)
        {
            problem.Extensions["codes"] = validation.Errors.ToDictionary(
                field => field.Key,
                field => field.Value.Select(Find).ToArray());
        }
    }
}
