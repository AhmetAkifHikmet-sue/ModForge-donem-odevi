namespace ModForge.SharedKernel.Constants;

public static class ModRoles
{
    public const string Guest = "Guest";
    public const string Member = "Member";
    public const string ModAuthor = "ModAuthor";
    public const string Moderator = "Moderator";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All =
    [
        Guest,
        Member,
        ModAuthor,
        Moderator,
        Admin
    ];
}

public static class ModSchemas
{
    public const string Platform = "platform";
    public const string Identity = "identity";
    public const string Games = "games";
    public const string Mods = "mods";
    public const string Files = "files";
    public const string Search = "search";
    public const string Moderation = "moderation";
    public const string Studio = "studio";
    public const string Community = "community";
    public const string Collections = "collections";
    public const string Forum = "forum";
    public const string Notifications = "notifications";
    public const string Monetization = "monetization";
}

public enum ModFileCategory
{
    Main = 1,
    Optional = 2,
    Update = 3,
    Old = 4,
    Miscellaneous = 5
}

public enum FileScanStatus
{
    Pending = 1,
    Scanning = 2,
    Clean = 3,
    Infected = 4,
    Failed = 5
}

public enum DependencyType
{
    Required = 1,
    Recommended = 2,
    Optional = 3
}

public static class SupportedLanguages
{
    public const string Turkish = "tr";
    public const string English = "en";
    public const string Default = Turkish;

    public static readonly IReadOnlyList<string> All = [Turkish, English];
}

public static class PolicyNames
{
    public const string RequireMember = "RequireMember";
    public const string RequireModAuthor = "RequireModAuthor";
    public const string RequireModerator = "RequireModerator";
    public const string RequireAdmin = "RequireAdmin";
}
