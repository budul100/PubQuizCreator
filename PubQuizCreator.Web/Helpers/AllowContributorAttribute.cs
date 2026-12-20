namespace PubQuizCreator.Web.Helpers;

/// <summary>
/// Marks a routable component as reachable for contributors. All other pages are admin only.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AllowContributorAttribute : Attribute
{
}
