namespace FitnessPlatform.Contracts.Profiles;

public static class MemberInformation
{
    public sealed record Section(string Heading, string Text);

    public static IReadOnlyList<Section> Terms { get; } =
    [
        new("Using RepPath", "RepPath lets you plan workouts, record activity, and review progress. Use the service lawfully and only access accounts and data you are authorized to use."),
        new("Your account", "Keep your sign-in details secure and provide accurate account information. Contact Support if you believe someone accessed your account without permission."),
        new("Training and AI", "Choose exercises and loads appropriate to you. Exercise guides and AI recaps may contain errors and are provided for general fitness information. They do not provide medical advice."),
        new("Membership", "The membership preview describes current and planned features. Subscription information describes how billing will be presented when purchases are available."),
        new("Questions", "Use Support in RepPath Settings for questions about your account or these terms.")
    ];

    public static IReadOnlyList<Section> Privacy { get; } =
    [
        new("Account and workout data", MemberPrivacyNotice.AccountData),
        new("Connected workouts", "If you connect a supported wearable or health app, permissions control the activity RepPath can import or export. Imported activity can appear in your workout history and progress."),
        new("AI features", "RepPath asks for your consent before using an external AI provider for supported AI features. Manage that choice in Privacy settings."),
        new("Optional analytics", MemberPrivacyNotice.Analytics),
        new("Export and deletion", $"Use Privacy settings to request your data export or account deletion. {MemberPrivacyNotice.Deletion}"),
        new("Questions", "Use Support in RepPath Settings for questions about your data.")
    ];

    public static IReadOnlyList<Section> Subscription { get; } =
    [
        new("Membership preview", "RepPath Plus displays a preview of the membership. Checkout is unavailable in this preview."),
        new("Planned subscriptions", "Weekly and annual options are planned. When checkout is enabled, review the total price, billing interval, renewal terms, and any offer before confirming."),
        new("Managing purchases", "If you purchase through an app store, use that store’s subscription settings to view or cancel the subscription. Review the store’s terms for billing and refund information.")
    ];
}
