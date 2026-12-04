using System.Net;
using System.Net.Sockets;

namespace CyPersonalWebsite.Api.Endpoints;

// A visitor's IP address, shortened before it's stored and kept for 60 days. The last part of an
// IPv4 address becomes 0 (203.0.113.57 is kept as 203.0.113.0), and an IPv6 address keeps only its
// first three groups (2001:db8:85a3::). That's enough to see the network and rough area a visit came
// from, but not the exact connection. The full address is never stored, and after KeepDays the
// shortened one is cleared too (see Services/VisitorIpCleanup.cs).
public static class VisitorIp
{
    public const int KeepDays = 60;

    // On Render, every request comes through Cloudflare, which puts the visitor's address in these
    // headers. Render's own proxy only adds to X-Forwarded-For, which a visitor could fill in
    // themselves, so that one isn't trusted.
    private static readonly string[] ClientHeaders = ["True-Client-IP", "CF-Connecting-IP"];

    // The visitor's address: from Cloudflare's headers on Render, or the connection's own address on
    // your computer, where there's no Cloudflare
    public static IPAddress? Of(HttpContext context)
    {
        foreach (var header in ClientHeaders)
        {
            if (IPAddress.TryParse(context.Request.Headers[header].ToString().Trim(), out var address))
            {
                return address;
            }
        }
        return context.Connection.RemoteIpAddress;
    }

    // The shortened address as text, or null when there's no address
    public static string? Shorten(IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        // An IPv4 address can arrive written as IPv6, like ::ffff:203.0.113.57
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        // How many bytes to keep: 3 of IPv4's 4, or 6 of IPv6's 16 (three groups of two bytes)
        var keep = address.AddressFamily switch
        {
            AddressFamily.InterNetwork => 3,
            AddressFamily.InterNetworkV6 => 6,
            _ => 0,
        };
        if (keep == 0)
        {
            return null;
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, keep, bytes.Length - keep);
        return new IPAddress(bytes).ToString();
    }
}
