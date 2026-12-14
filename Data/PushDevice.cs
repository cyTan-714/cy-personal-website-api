using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// One phone that gets this member's notifications: the "push subscription" the installed app gets from
// Apple or Google when the member turns notifications on (Part 81). One row in "push_devices".
//
// Endpoint is a private address at the phone's push service (web.push.apple.com for an iPhone,
// fcm.googleapis.com for Android); P256dh and Auth are the phone's keys, so only that phone can read
// what we send. A bit like the address Laravel's routeNotificationFor() returns for a channel.
// Nothing here says who the member is: the push service only ever sees the encrypted message.
//
// An address belongs to one account at a time: signing in as someone else on the same phone moves it.
// The row goes when the phone turns notifications off, when the push service says the address is gone
// (404 or 410), or with the account.
public class PushDevice
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    [MaxLength(PushDevices.EndpointMaxLength)]
    public string Endpoint { get; set; } = "";

    [MaxLength(PushDevices.KeyMaxLength)]
    public string P256dh { get; set; } = "";

    [MaxLength(PushDevices.KeyMaxLength)]
    public string Auth { get; set; } = "";

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
