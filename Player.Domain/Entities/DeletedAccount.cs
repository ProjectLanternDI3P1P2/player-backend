using System.Security.Cryptography;
using System.Text;

namespace Player.Domain.Entities;

public static class DeletedAccount
{
    public const string Status = "Deleted";
    public const string AnonymousPlayerName = "Deleted player";
    public const string AnonymousHeroName = "Anonymous hero";
    public const string SubjectMarkerPrefix = "deleted:";

    public static string SubjectMarker(string subject) =>
        SubjectMarkerPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)));
}
