using System.Security.Claims;
using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// Who's looking at someone else's sessions. A member is anyone signed in whose account the owner has
// approved; a visitor is everyone else, an account still waiting for approval included.
public enum Viewer
{
    Visitor,
    Member,
}

// The one rule for every page that shows someone's sessions to other people: each session goes only
// to the people its visibility allows, and in as much detail as it allows.
//
//   Private    nobody else
//   Community  members, in full
//   Summary    "Public summary": visitors see the date, time and totals; members see it in full
//   Public     everyone, in full
//
// A page's numbers, like a streak or a record, use only the sessions its viewer can see, so they
// never hint at the others. Your own pages (the dashboard, your sessions) don't go through this: they
// show you all of yours. Like a Laravel policy, written once and used by every page.
public static class SessionAccess
{
    // Who's looking: a member when an approved account's login cookie came along, a visitor otherwise.
    // These pages answer everyone, so a waiting account isn't turned away, it just sees what visitors
    // see. asVisitor lets a member see a page the way visitors do, to check what's public.
    public static Viewer ViewerOf(ClaimsPrincipal user, bool asVisitor = false) =>
        user.FindUserId() is not null && !MemberApproval.IsPending(user) && !asVisitor
            ? Viewer.Member
            : Viewer.Visitor;

    // The sessions this viewer may see, like a Laravel query scope: ->visibleTo($viewer). Each level is
    // named, rather than "anything but private", so a level added later stays off every page until
    // it's added here on purpose.
    public static IQueryable<TrainingSession> VisibleTo(this IQueryable<TrainingSession> sessions, Viewer viewer) =>
        viewer == Viewer.Member
            ? sessions.Where(s => s.Visibility == Visibility.Community
                || s.Visibility == Visibility.Summary
                || s.Visibility == Visibility.Public)
            : sessions.Where(s => s.Visibility == Visibility.Summary || s.Visibility == Visibility.Public);

    // Whether this viewer sees everything in a session, or only its date, time and totals
    public static bool InFull(Visibility visibility, Viewer viewer) =>
        visibility == Visibility.Public
        || (viewer == Viewer.Member && (visibility == Visibility.Community || visibility == Visibility.Summary));
}
