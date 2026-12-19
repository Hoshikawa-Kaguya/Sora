using Sora.Command.InternalEntities;
using Xunit;

namespace Sora.Tests.Unit.Command;

#region Test Command Groups

/// <summary>Scanned commands exercising RequireMention and MatchAllSegments attributes.</summary>
[CommandGroup(Name = "addressing-test")]
public static class AddressingTestCommands
{
    public static int MentionRequiredCount;
    public static int AllSegmentsCount;
    public static int DefaultCount;

    public static void Reset()
    {
        MentionRequiredCount = 0;
        AllSegmentsCount     = 0;
        DefaultCount         = 0;
        PassThroughBeforeAttribute.Reset();
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [PassThroughBefore]
    [Command(Expressions = ["status"], MatchType = MatchType.Full, RequireMention = true)]
    public static ValueTask Status(MessageReceivedEvent e)
    {
        Interlocked.Increment(ref MentionRequiredCount);
        return ValueTask.CompletedTask;
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [PassThroughBefore]
    [Command(Expressions = [@"^\[@\d+\]\s*praise$"], MatchType = MatchType.Regex, MatchAllSegments = true)]
    public static ValueTask Praise(MessageReceivedEvent e)
    {
        Interlocked.Increment(ref AllSegmentsCount);
        return ValueTask.CompletedTask;
    }

    /// <see cref="CommandAttribute" />
    [Command(Expressions = ["lookup"], MatchType = MatchType.Full)]
    public static ValueTask Lookup(MessageReceivedEvent e)
    {
        Interlocked.Increment(ref DefaultCount);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Scanned command group with prefix combined with MatchAllSegments.</summary>
[CommandGroup(Name = "prefixed-all-segments", Prefix = "/")]
public static class PrefixedAllSegmentsCommands
{
    public static int ExecCount;

    public static void Reset() => ExecCount = 0;

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Command(Expressions = [@"^pic\s*\[image\]$"], MatchType = MatchType.Regex, MatchAllSegments = true)]
    public static ValueTask Pic(MessageReceivedEvent e)
    {
        Interlocked.Increment(ref ExecCount);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Scanned commands with misconfigured RequireMention combinations for warning tests.</summary>
public static class MisconfiguredMentionCommands
{
    /// <see cref="CommandAttribute.RequireMention" />
    [Command(Expressions = ["both"], RequireMention = true, MatchAllSegments = true)]
    public static ValueTask BothFlags(MessageReceivedEvent e) => ValueTask.CompletedTask;

    /// <see cref="CommandAttribute.RequireMention" />
    [Command(Expressions = ["friend"], SourceScope = MessageSourceScope.Friend | MessageSourceScope.Temp, RequireMention = true)]
    public static ValueTask NonGroupMention(MessageReceivedEvent e) => ValueTask.CompletedTask;
}

/// <summary>Custom segment subclass used to verify unknown-segment fallback formatting.</summary>
internal sealed record CustomWidgetSegment() : Segment(SegmentType.MarketFace, SegmentDirection.Incoming);

#endregion

/// <summary>
///     Unit tests for leading addressing, <see cref="CommandAttribute.RequireMention" />,
///     <see cref="CommandAttribute.MatchAllSegments" />, and <see cref="CommandSegmentFormatter" />.
/// </summary>
[Collection("Command.Unit")]
[Trait("Category", "Unit")]
public class CommandAddressingAndSegmentsTests : IDisposable
{
    private const long BOT_ID   = 10000L;
    private const long OTHER_ID = 20000L;

    public CommandAddressingAndSegmentsTests()
    {
        AddressingTestCommands.Reset();
        PrefixedAllSegmentsCommands.Reset();
    }

    public void Dispose()
    {
        AddressingTestCommands.Reset();
        PrefixedAllSegmentsCommands.Reset();
    }

    /// <summary>Shorthand for the xUnit v3 test cancellation token.</summary>
    private static CancellationToken CT => TestContext.Current.CancellationToken;

#region Leading Addressing (Default Mode)

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_BareText_Matches()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(new MessageBody("lookup"));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
        Assert.False(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingMentionSelf_Matches()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionSegment { Target = BOT_ID }, new TextSegment { Text = " lookup" }]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
        Assert.False(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingWhitespaceThenMentionSelf_Matches()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new TextSegment { Text      = "  \t " },
                new MentionSegment { Target = BOT_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingMentionSelfFollowedByMentionOther_Matches()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new MentionSegment { Target = BOT_ID },
                new TextSegment { Text      = " " },
                new MentionSegment { Target = OTHER_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingMentionOther_DoesNotMatchAndPreservesEventChain()
    {
        CommandManager          manager  = new();
        CountingBeforeAttribute filter   = new();
        bool                    executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            ["lookup"],
            beforeFilters: [filter]);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionSegment { Target = OTHER_ID }, new TextSegment { Text = " lookup" }]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
        Assert.Equal(0, filter.CallCount);
        Assert.True(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingMentionOtherThenSelf_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new MentionSegment { Target = OTHER_ID },
                new MentionSegment { Target = BOT_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
        Assert.True(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingMentionAll_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionAllSegment(), new TextSegment { Text = " lookup" }]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
        Assert.True(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_LeadingWhitespaceThenMentionOther_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new TextSegment { Text      = "   " },
                new MentionSegment { Target = OTHER_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_ReplyFollowedByMentionOther_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new ReplySegment { TargetId = 42L, SenderId = OTHER_ID },
                new MentionSegment { Target = OTHER_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
        Assert.True(evt.IsContinueEventChain);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_ReplyFollowedByMentionSelfOrText_Matches()
    {
        CommandManager manager = new();
        int            count   = 0;
        RegisterDefault(manager, "lookup", () => count++);

        MessageReceivedEvent withSelf = CreateEvent(
            new MessageBody(
            [
                new ReplySegment { TargetId = 42L, SenderId = OTHER_ID },
                new MentionSegment { Target = BOT_ID },
                new TextSegment { Text      = " lookup" }
            ]));
        MessageReceivedEvent withText = CreateEvent(
            new MessageBody(
            [
                new ReplySegment { TargetId = 42L, SenderId = OTHER_ID },
                new TextSegment { Text      = " lookup" }
            ]));

        await manager.HandleMessageEventAsync(withSelf, CT);
        await manager.HandleMessageEventAsync(withText, CT);

        Assert.Equal(2, count);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_NonLeadingMentionOtherAndLeadingImage_Matches()
    {
        CommandManager manager = new();
        int            count   = 0;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                count++;
                return ValueTask.CompletedTask;
            },
            ["^ask"],
            MatchType.Regex);

        MessageReceivedEvent trailingMention = CreateEvent(
            new MessageBody(
            [
                new TextSegment { Text      = "ask who " },
                new MentionSegment { Target = OTHER_ID }
            ]));
        MessageReceivedEvent leadingImage = CreateEvent(
            new MessageBody(
            [
                new ImageSegment { Url = "https://example.invalid/a.png" },
                new TextSegment { Text = "ask" }
            ]));

        await manager.HandleMessageEventAsync(trailingMention, CT);
        await manager.HandleMessageEventAsync(leadingImage, CT);

        Assert.Equal(2, count);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task DefaultMode_UnsetSelfId_RejectsLeadingMention()
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionSegment { Target = 0L }, new TextSegment { Text = " lookup" }]),
            selfId: 0L);
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
    }

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Theory]
    [InlineData(MessageSourceType.Friend)]
    [InlineData(MessageSourceType.Temp)]
    public async Task DefaultMode_PrivateSourceWithLeadingMentionOther_DoesNotMatch(MessageSourceType source)
    {
        CommandManager manager  = new();
        bool           executed = false;
        RegisterDefault(manager, "lookup", () => executed = true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionSegment { Target = OTHER_ID }, new TextSegment { Text = " lookup" }]),
            source: source);
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
    }

#endregion

#region RequireMention Tests

    /// <see cref="CommandAttribute.RequireMention" />
    [Fact]
    public async Task RequireMention_GroupBareText_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            ["status"],
            requireMention: true);

        MessageReceivedEvent evt = CreateEvent(new MessageBody("status"));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(executed);
        Assert.True(evt.IsContinueEventChain);
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [Fact]
    public async Task RequireMention_GroupLeadingMentionSelfAndReplySelf_Matches()
    {
        CommandManager manager = new();
        int            count   = 0;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                count++;
                return ValueTask.CompletedTask;
            },
            ["status"],
            requireMention: true);

        await manager.HandleMessageEventAsync(
            CreateEvent(new MessageBody([new MentionSegment { Target = BOT_ID }, new TextSegment { Text = " status" }])),
            CT);
        await manager.HandleMessageEventAsync(
            CreateEvent(
                new MessageBody(
                [
                    new MentionSegment { Target = BOT_ID },
                    new MentionSegment { Target = OTHER_ID },
                    new TextSegment { Text      = " status" }
                ])),
            CT);
        await manager.HandleMessageEventAsync(
            CreateEvent(
                new MessageBody(
                [
                    new ReplySegment { TargetId = 10L, SenderId = OTHER_ID },
                    new MentionSegment { Target = BOT_ID },
                    new TextSegment { Text      = " status" }
                ])),
            CT);

        Assert.Equal(3, count);
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [Fact]
    public async Task RequireMention_GroupTrailingMentionOrImageBeforeMention_DoesNotMatch()
    {
        CommandManager manager = new();
        int            count   = 0;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                count++;
                return ValueTask.CompletedTask;
            },
            ["status"],
            requireMention: true);

        await manager.HandleMessageEventAsync(
            CreateEvent(new MessageBody([new TextSegment { Text = "status " }, new MentionSegment { Target = BOT_ID }])),
            CT);
        await manager.HandleMessageEventAsync(
            CreateEvent(
                new MessageBody(
                [
                    new ImageSegment { Url      = "https://example.invalid/a.png" },
                    new MentionSegment { Target = BOT_ID },
                    new TextSegment { Text      = " status" }
                ])),
            CT);
        await manager.HandleMessageEventAsync(
            CreateEvent(
                new MessageBody(
                [
                    new ReplySegment { TargetId = 10L, SenderId = OTHER_ID },
                    new TextSegment { Text      = " status" }
                ])),
            CT);

        Assert.Equal(0, count);
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [Theory]
    [InlineData(MessageSourceType.Friend)]
    [InlineData(MessageSourceType.Temp)]
    public async Task RequireMention_NonGroupSource_Ignored(MessageSourceType source)
    {
        CommandManager manager  = new();
        bool           executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            ["status"],
            requireMention: true);

        MessageReceivedEvent evt = CreateEvent(new MessageBody("status"), source: source);
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [Fact]
    public async Task RequireMention_WithMatchAllSegments_Ignored()
    {
        CommandManager manager  = new();
        bool           executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            ["status"],
            requireMention: true,
            matchAllSegments: true);

        MessageReceivedEvent evt = CreateEvent(new MessageBody("status"));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
    }

#endregion

#region MatchAllSegments & Segment Tokens Tests

    /// <see cref="CommandSegmentFormatter.FormatAllSegments" />
    [Fact]
    public void FormatAllSegments_FormatsAllBuiltInSegmentTypesAndFallback()
    {
        ReceivedMessageBody body = ReceivedMessageBody.From(
        [
            new TextSegment { Text      = "  [literal] " },
            new MentionSegment { Target = 12345L },
            new MentionAllSegment(),
            new ImageSegment(),
            new AudioSegment(),
            new VideoSegment(),
            new FileSegment(),
            new FaceSegment { FaceId    = "178" },
            new ReplySegment { TargetId = 42L },
            new ForwardSegment(),
            new MarketFaceSegment(),
            new LightAppSegment(),
            new XmlSegment(),
            new MarkdownSegment { Content = "# ignored" },
            new CustomWidgetSegment(),
            new TextSegment { Text        = " end  " }
        ]);

        string formatted = CommandSegmentFormatter.FormatAllSegments(body);

        Assert.Equal(
            "[literal] [@12345][@all][image][audio][video][file][face][reply][forward][market_face][light_app][xml][markdown][market_face] end",
            formatted);
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task MatchAllSegments_MatchesLeadingMentionOtherWhileDefaultCommandSkips()
    {
        CommandManager manager        = new();
        bool           defaultRan     = false;
        bool           allSegmentsRan = false;

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                defaultRan = true;
                return ValueTask.CompletedTask;
            },
            ["praise"],
            priority: 10);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                allSegmentsRan = true;
                return ValueTask.CompletedTask;
            },
            [@"^\[@\d+\]\s*praise$"],
            MatchType.Regex,
            priority: 1,
            matchAllSegments: true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new MentionSegment { Target = OTHER_ID }, new TextSegment { Text = " praise" }]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(defaultRan);
        Assert.True(allSegmentsRan);
        Assert.False(evt.IsContinueEventChain);
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task MatchAllSegments_MatchesReplyWithAutoMention()
    {
        CommandManager manager  = new();
        bool           executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            [@"^\[reply\]\[@\d+\]\s*record\s+.+$"],
            MatchType.Regex,
            matchAllSegments: true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody(
            [
                new ReplySegment { TargetId = 42L, SenderId = OTHER_ID },
                new MentionSegment { Target = OTHER_ID },
                new TextSegment { Text      = " record rule" }
            ]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.True(executed);
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task MatchAllSegments_PureNonTextMessage_MatchesEvenWithDefaultCommandRegistered()
    {
        CommandManager manager        = new();
        bool           defaultRan     = false;
        bool           allSegmentsRan = false;

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                defaultRan = true;
                return ValueTask.CompletedTask;
            },
            ["ping"],
            priority: 10);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                allSegmentsRan = true;
                return ValueTask.CompletedTask;
            },
            ["[image]"],
            MatchType.Full,
            matchAllSegments: true);

        MessageReceivedEvent evt = CreateEvent(
            new MessageBody([new ImageSegment { Url = "https://example.invalid/a.png" }]));
        await manager.HandleMessageEventAsync(evt, CT);

        Assert.False(defaultRan);
        Assert.True(allSegmentsRan);
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task MatchAllSegments_WhitespaceOnlyMessage_DoesNotMatch()
    {
        CommandManager manager  = new();
        bool           executed = false;
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                executed = true;
                return ValueTask.CompletedTask;
            },
            [".*"],
            MatchType.Regex,
            matchAllSegments: true);

        await manager.HandleMessageEventAsync(CreateEvent(new MessageBody("   ")), CT);

        Assert.False(executed);
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task ScannedCommands_AttributesAndFilterContextPropagateFlags()
    {
        CommandManager manager = new();
        manager.TestRegistration().ScanType(typeof(AddressingTestCommands));
        manager.TestRegistration().ScanType(typeof(PrefixedAllSegmentsCommands));

        // RequireMention command: bare text fails, @Bot succeeds and exposes RequireMention=true in filter context
        await manager.HandleMessageEventAsync(CreateEvent(new MessageBody("status")), CT);
        Assert.Equal(0, AddressingTestCommands.MentionRequiredCount);

        await manager.HandleMessageEventAsync(
            CreateEvent(new MessageBody([new MentionSegment { Target = BOT_ID }, new TextSegment { Text = " status" }])),
            CT);
        Assert.Equal(1, AddressingTestCommands.MentionRequiredCount);
        Assert.NotNull(PassThroughBeforeAttribute.LastContext);
        Assert.True(PassThroughBeforeAttribute.LastContext.RequireMention);
        Assert.False(PassThroughBeforeAttribute.LastContext.MatchAllSegments);

        // MatchAllSegments command: [@Other] praise succeeds and exposes MatchAllSegments=true in filter context
        await manager.HandleMessageEventAsync(
            CreateEvent(new MessageBody([new MentionSegment { Target = OTHER_ID }, new TextSegment { Text = " praise" }])),
            CT);
        Assert.Equal(1, AddressingTestCommands.AllSegmentsCount);
        Assert.NotNull(PassThroughBeforeAttribute.LastContext);
        Assert.False(PassThroughBeforeAttribute.LastContext.RequireMention);
        Assert.True(PassThroughBeforeAttribute.LastContext.MatchAllSegments);

        // Prefixed MatchAllSegments command
        await manager.HandleMessageEventAsync(
            CreateEvent(new MessageBody([new TextSegment { Text = "/pic " }, new ImageSegment()])),
            CT);
        Assert.Equal(1, PrefixedAllSegmentsCommands.ExecCount);
    }

#endregion

#region Registration Warning Tests

    /// <see cref="CommandManager.RegisterDynamicCommand" />
    [Fact]
    public void DynamicCommand_MisconfiguredRequireMention_LogsWarnings()
    {
        CommandManager       manager = new();
        WarningCaptureLogger logger  = WarningCaptureLogger.InjectInto(manager);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ => ValueTask.CompletedTask,
            ["both"],
            requireMention: true,
            matchAllSegments: true);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ => ValueTask.CompletedTask,
            ["private-mention"],
            sourceScope: MessageSourceScope.Friend | MessageSourceScope.Temp,
            requireMention: true);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ => ValueTask.CompletedTask,
            ["valid-mention"],
            sourceScope: MessageSourceScope.Any,
            requireMention: true);

        Assert.Single(logger.Warnings, w => w.Contains("MatchAllSegments"));
        Assert.Single(logger.Warnings, w => w.Contains("does not include Group"));
        Assert.Equal(2, logger.Warnings.Count);
    }

    /// <see cref="CommandManager.ScanType" />
    [Fact]
    public void ScannedCommands_MisconfiguredRequireMention_LogsWarnings()
    {
        CommandManager       manager = new();
        WarningCaptureLogger logger  = WarningCaptureLogger.InjectInto(manager);

        manager.TestRegistration().ScanType(typeof(MisconfiguredMentionCommands));

        Assert.Single(
            logger.Warnings,
            w => w.Contains(nameof(MisconfiguredMentionCommands.BothFlags)) && w.Contains("MatchAllSegments"));
        Assert.Single(
            logger.Warnings,
            w => w.Contains(nameof(MisconfiguredMentionCommands.NonGroupMention)) && w.Contains("does not include Group"));
    }

    /// <see cref="CommandManager.RegisterDynamicCommand" />
    [Fact]
    public void DynamicCommand_EmptySourceScopeWithRequireMention_LogsOnlyEmptySourceScopeWarning()
    {
        CommandManager       manager = new();
        WarningCaptureLogger logger  = WarningCaptureLogger.InjectInto(manager);

        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ => ValueTask.CompletedTask,
            ["never"],
            sourceScope: 0,
            requireMention: true);

        Assert.Single(logger.Warnings);
        Assert.Contains("without any message source", logger.Warnings[0]);
    }

#endregion

    private static void RegisterDefault(CommandManager manager, string expression, Action onExecuted) =>
        manager.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandAddressingAndSegmentsTests),
            _ =>
            {
                onExecuted();
                return ValueTask.CompletedTask;
            },
            [expression]);

    private static MessageReceivedEvent CreateEvent(
        MessageBody       body,
        MessageSourceType source = MessageSourceType.Group,
        long              selfId = BOT_ID) =>
        new()
        {
            Api          = null!,
            ConnectionId = Guid.NewGuid(),
            SelfId       = selfId,
            Time         = DateTime.Now,
            Message = new MessageContext
            {
                MessageId  = 1,
                SourceType = source,
                GroupId    = source == MessageSourceType.Group ? 100L : 0L,
                SenderId   = 300L,
                Body       = body
            }
        };
}
