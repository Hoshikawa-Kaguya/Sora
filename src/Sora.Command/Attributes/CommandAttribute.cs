namespace Sora.Command.Attributes;

/// <summary>
///     Marks a method as a command handler. Supports both static and instance methods.
///     Instance methods use singleton instances per declaring type.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CommandAttribute : Attribute
{
    /// <summary>Whether to block the event chain after this command matches. Default is <c>true</c></summary>
    public bool BlockAfterMatch { get; set; } = true;

    /// <summary>Description for help text.</summary>
    public string Description { get; set; } = "";

    /// <summary>Match expressions (regex patterns, keywords, or full-text strings).</summary>
    public string[] Expressions { get; set; } = [];

    /// <summary>Matching strategy.</summary>
    public MatchType MatchType { get; set; } = MatchType.Full;

    /// <summary>Minimum member role required to execute this command.</summary>
    public MemberRole PermissionLevel { get; set; } = MemberRole.Member;

    /// <summary>Requires the event actor to be a configured super user, in addition to PermissionLevel.</summary>
    public bool SuperUserOnly { get; set; }

    /// <summary>Higher priority commands are matched first.</summary>
    public int Priority { get; set; }

    /// <summary>
    ///     Prevents the same user from triggering this command again while a previous invocation is still executing.
    ///     When enabled, a second trigger from the same user/context is silently skipped (with a warning log).
    ///     This also covers continuous-dialog scenarios where the handler is awaiting <c>WaitForNextMessageAsync</c>.
    ///     Default is <c>true</c>.
    /// </summary>
    public bool PreventReentry { get; set; } = true;

    /// <summary>
    ///     Optional plain-text message sent to the user when their command is rejected due to re-entry.
    ///     Only effective when <see cref="PreventReentry" /> is <c>true</c>.
    ///     Leave empty (default) for silent rejection (log only).
    /// </summary>
    public string ReentryMessage { get; set; } = "";

    /// <summary>
    ///     Message sources this command accepts. Values can be combined, for example
    ///     <c>MessageSourceScope.Friend | MessageSourceScope.Temp</c>. Default is <see cref="MessageSourceScope.Any" />.
    /// </summary>
    public MessageSourceScope SourceScope { get; set; } = MessageSourceScope.Any;

    /// <summary>
    ///     Requires group messages to open with a leading mention targeting the bot account (after optional leading
    ///     whitespace and reply segments). Ignored when <see cref="MatchAllSegments" /> is <c>true</c>, or when the
    ///     message comes from a non-group source (<see cref="MessageSourceType.Friend" /> or
    ///     <see cref="MessageSourceType.Temp" />). Default is <c>false</c>.
    /// </summary>
    public bool RequireMention { get; set; }

    /// <summary>
    ///     When <c>true</c>, bypasses leading-addressing checks (and ignores <see cref="RequireMention" />) and matches
    ///     expressions against all segments formatted with read-only segment tokens (for example <c>[@12345]</c>,
    ///     <c>[@all]</c>, <c>[image]</c>, <c>[audio]</c>). When <c>false</c> (default), rejects messages whose leading
    ///     addressing targets another user or <c>@all</c> and matches plain text only.
    /// </summary>
    public bool MatchAllSegments { get; set; }
}