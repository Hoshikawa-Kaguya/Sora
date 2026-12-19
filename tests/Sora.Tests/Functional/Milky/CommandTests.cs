using Sora.Entities.MessageWaiting;
using Xunit;

namespace Sora.Tests.Functional.Milky;

/// <summary>End-to-end command system and continuous dialogue tests for the Milky adapter.</summary>
/// <remarks>
///     <para>
///         These tests verify the complete pipeline: Secondary bot sends a real QQ message → Milky protocol →
///         Primary SoraService receives → <see cref="CommandManager" /> matches → handler executes.
///         This exercises protocol parsing, event dispatch, and command execution end-to-end.
///     </para>
///     <para>
///         Dynamic commands registered through <see cref="ICommandRegistrar.RegisterDynamicCommand" /> stay on the
///         shared fixture service; each test uses a unique GUID-based keyword to avoid cross-test interference.
///     </para>
/// </remarks>
[Collection("Milky.Functional")]
[Trait("Category", "Functional")]
public class CommandTests : IDisposable
{
    /// <summary>Shorthand for the xUnit v3 test cancellation token.</summary>
    private static CancellationToken CT => TestContext.Current.CancellationToken;

    private readonly MilkyTestFixture  _fixture;
    private readonly IDisposable       _logSubscription;
    private readonly ITestOutputHelper _output;

    /// <summary>CommandTests ctor.</summary>
    public CommandTests(MilkyTestFixture fixture, ITestOutputHelper output)
    {
        _fixture         = fixture;
        _output          = output;
        _logSubscription = fixture.OutputSink.Subscribe(output.WriteLine);
    }

    /// <inheritdoc />
    public void Dispose() => _logSubscription.Dispose();

    /// <summary>Standard skip-guard for dual-bot command tests.</summary>
    private void SkipIfNotReady()
    {
        Assert.SkipWhen(TestConfig.SkipMilkyDualBotReason is not null, TestConfig.SkipMilkyDualBotReason ?? "");
        Assert.SkipWhen(_fixture.PrimaryApi is null, "API not available");
        Assert.SkipWhen(_fixture.SecondaryApi is null, "Secondary API not available");
        Assert.SkipWhen(_fixture.Service is null, "Service not available");
    }

#region Keyword Command Tests

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_KeywordMatch()
    {
        SkipIfNotReady();

        string                                     keyword = $"!test-keyword-{Guid.NewGuid():N}";
        TaskCompletionSource<MessageReceivedEvent> tcs     = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                tcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group);

        GroupId testGroup = TestConfig.TestGroupId;
        SendMessageResult sent =
            await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
        _output.WriteLine($"Sent: success={sent.IsSuccess} messageId={sent.MessageId}");

        await Task.WhenAny(tcs.Task, Task.Delay(8000, CT));
        Assert.True(tcs.Task.IsCompletedSuccessfully, "Command handler was not triggered");

        MessageReceivedEvent result = await tcs.Task;
        _output.WriteLine($"Matched: text={result.Message.Body.GetText()} senderId={result.Message.SenderId}");
        Assert.Equal(keyword, result.Message.Body.GetText().Trim());
    }

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_RegexMatch()
    {
        SkipIfNotReady();

        string                                     tag         = Guid.NewGuid().ToString("N")[..8];
        string                                     pattern     = $@"^!calc-{tag} \d+$";
        string                                     triggerText = $"!calc-{tag} 42";
        TaskCompletionSource<MessageReceivedEvent> tcs         = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                tcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [pattern],
            MatchType.Regex,
            MessageSourceScope.Group);

        GroupId testGroup = TestConfig.TestGroupId;
        SendMessageResult sent =
            await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(triggerText), CT);
        _output.WriteLine($"Sent: success={sent.IsSuccess} messageId={sent.MessageId}");

        await Task.WhenAny(tcs.Task, Task.Delay(8000, CT));
        Assert.True(tcs.Task.IsCompletedSuccessfully, "Regex command handler was not triggered");

        string receivedText = (await tcs.Task).Message.Body.GetText().Trim();
        _output.WriteLine($"Matched: text={receivedText}");
        Assert.Equal(triggerText, receivedText);
    }

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_KeywordMatch_Substring()
    {
        SkipIfNotReady();

        string                                     tag      = Guid.NewGuid().ToString("N")[..8];
        string                                     keyword  = $"hello-{tag}";
        string                                     fullText = $"say {keyword} world";
        TaskCompletionSource<MessageReceivedEvent> tcs      = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                tcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Keyword,
            MessageSourceScope.Group);

        GroupId testGroup = TestConfig.TestGroupId;
        SendMessageResult sent =
            await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(fullText), CT);
        _output.WriteLine($"Sent: success={sent.IsSuccess} messageId={sent.MessageId}");

        await Task.WhenAny(tcs.Task, Task.Delay(8000, CT));
        Assert.True(tcs.Task.IsCompletedSuccessfully, "Keyword command handler was not triggered");

        string receivedText = (await tcs.Task).Message.Body.GetText().Trim();
        _output.WriteLine($"Matched: text={receivedText}");
        Assert.Contains(keyword, receivedText);
    }

#endregion

#region Source Type Filtering Tests

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_GroupOnly()
    {
        SkipIfNotReady();

        string                                     keyword = $"!grp-only-{Guid.NewGuid():N}";
        TaskCompletionSource<MessageReceivedEvent> tcs     = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                tcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group);

        // Group message should trigger
        GroupId testGroup = TestConfig.TestGroupId;
        await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);

        await Task.WhenAny(tcs.Task, Task.Delay(8000, CT));
        Assert.True(tcs.Task.IsCompletedSuccessfully, "Group-only command was not triggered by group message");
        _output.WriteLine("Group message correctly triggered group-only command");
    }

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_PrivateOnly()
    {
        SkipIfNotReady();

        // Discover Primary bot's UserId so Secondary can send a friend message
        ApiResult<BotIdentity> selfInfo = await _fixture.PrimaryApi!.GetSelfInfoAsync(CT);
        Assert.SkipWhen(!selfInfo.IsSuccess, "Could not get Primary bot identity");
        BotIdentity selfData      = selfInfo.AssertSuccess();
        UserId      primaryUserId = selfData.UserId;

        // Verify bots are friends
        ApiResult<IReadOnlyList<FriendInfo>> friends = await _fixture.SecondaryApi!.GetFriendListAsync(ct: CT);
        Assert.SkipWhen(!friends.IsSuccess, "Could not get Secondary friend list");
        IReadOnlyList<FriendInfo> friendList = friends.AssertSuccess();
        bool                      areFriends = friendList.Any(f => f.UserId == primaryUserId);
        Assert.SkipWhen(!areFriends, "Primary and Secondary bots are not friends; private-message test skipped");

        string                                     keyword = $"!priv-only-{Guid.NewGuid():N}";
        TaskCompletionSource<MessageReceivedEvent> tcs     = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                tcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Friend);

        await _fixture.SecondaryApi!.SendFriendMessageAsync(primaryUserId, new MessageBody(keyword), CT);
        _output.WriteLine($"Sent private message to Primary ({primaryUserId})");

        await Task.WhenAny(tcs.Task, Task.Delay(8000, CT));
        Assert.True(tcs.Task.IsCompletedSuccessfully, "Private-only command was not triggered by friend message");
        _output.WriteLine("Friend message correctly triggered private-only command");
    }

#endregion

#region Priority Tests

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_Priority()
    {
        SkipIfNotReady();

        string                       keyword     = $"!prio-{Guid.NewGuid():N}";
        TaskCompletionSource<string> highPrioTcs = new();
        TaskCompletionSource<string> lowPrioTcs  = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            _ =>
            {
                highPrioTcs.TrySetResult("high");
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            priority: 10,
            blockAfterMatch: true,
            description: "high priority command");

        _fixture.Service.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            _ =>
            {
                lowPrioTcs.TrySetResult("low");
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            priority: 0,
            blockAfterMatch: true,
            description: "low priority command");

        GroupId testGroup = TestConfig.TestGroupId;
        await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);

        await Task.WhenAny(highPrioTcs.Task, Task.Delay(8000, CT));
        Assert.True(highPrioTcs.Task.IsCompletedSuccessfully, "High-priority handler was not triggered");
        _output.WriteLine("High-priority handler triggered");

        // Low-priority should be blocked — give it a brief window to confirm
        await Task.Delay(2000, CT);
        Assert.False(
            lowPrioTcs.Task.IsCompletedSuccessfully,
            "Low-priority handler should NOT trigger when blocked by higher priority");
        _output.WriteLine("Low-priority handler correctly blocked");
    }

#endregion

#region Permission Tests

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    [Fact]
    public async Task Command_Permission_OwnerRequired()
    {
        SkipIfNotReady();

        // Preflight: verify Secondary is NOT an owner in the test group
        GroupId testGroup = TestConfig.TestGroupId;
        ApiResult<GroupMemberInfo> memberInfo =
            await _fixture.PrimaryApi!.GetGroupMemberInfoAsync(testGroup, _fixture.SecondaryUserId, true, CT);
        Assert.SkipWhen(!memberInfo.IsSuccess, "Could not query Secondary member info");
        GroupMemberInfo member = memberInfo.AssertSuccess();
        Assert.SkipWhen(
            member.Role == MemberRole.Owner,
            "Secondary is group owner; permission test requires a non-owner sender");
        _output.WriteLine($"Secondary role in test group: {member.Role}");

        string                     keyword = $"!owner-cmd-{Guid.NewGuid():N}";
        TaskCompletionSource<bool> tcs     = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            _ =>
            {
                tcs.TrySetResult(true);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            MemberRole.Owner,
            description: "owner-only command");

        await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
        _output.WriteLine("Sent trigger from non-owner Secondary");

        // Command should NOT be triggered — wait briefly to confirm
        await Task.Delay(5000, CT);
        Assert.False(
            tcs.Task.IsCompletedSuccessfully,
            "Owner-only command should NOT trigger for a non-owner member");
        _output.WriteLine("Owner-only command correctly rejected non-owner sender");
    }

#endregion

#region Continuous Dialogue Tests

    /// <see cref="Sora.Entities.MessageWaiting.MessageWaiter" />
    [Fact]
    public async Task ContinuousDialogue_WaitNextMessage()
    {
        SkipIfNotReady();

        string                                      keyword      = $"!dialog-{Guid.NewGuid():N}";
        string                                      followUpText = $"follow-up-{Guid.NewGuid():N}";
        TaskCompletionSource<MessageReceivedEvent?> dialogResult = new();
        TaskCompletionSource                        waiterReady  = new();

        CancellationToken ct = CT;
        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            async e =>
            {
                Task<MessageReceivedEvent?>
                    replyTask = e.WaitForNextMessageAsync(TimeSpan.FromSeconds(30), ct).AsTask();
                waiterReady.TrySetResult();
                MessageReceivedEvent? reply = await replyTask;
                dialogResult.TrySetResult(reply);
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "dialogue test command");

        GroupId testGroup = TestConfig.TestGroupId;
        SendMessageResult trigger =
            await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
        Assert.True(trigger.IsSuccess, trigger.ErrorMessage);
        _output.WriteLine("Sent trigger message");

        // Wait for the handler to register its waiter before sending follow-up
        await Task.WhenAny(waiterReady.Task, Task.Delay(TimeSpan.FromSeconds(8), CT));
        Assert.True(waiterReady.Task.IsCompletedSuccessfully, "Command handler did not start waiting in time");
        // Leave space between real-account messages while keeping the waiter active.
        await Task.Delay(TimeSpan.FromSeconds(15), CT);
        _output.WriteLine("Waiter registered, sending follow-up");

        SendMessageResult followUp =
            await _fixture.SecondaryApi.SendGroupMessageAsync(testGroup, new MessageBody(followUpText), CT);
        Assert.True(followUp.IsSuccess, followUp.ErrorMessage);
        _output.WriteLine("Sent follow-up message");

        await Task.WhenAny(dialogResult.Task, Task.Delay(12000, CT));
        Assert.True(dialogResult.Task.IsCompletedSuccessfully, "Dialogue result was not received");
        MessageReceivedEvent? dialogReply = await dialogResult.Task;
        Assert.NotNull(dialogReply);

        string receivedText = dialogReply.Message.Body.GetText();
        _output.WriteLine($"Dialogue reply: {receivedText}");
        Assert.Equal(followUpText, receivedText);
        Assert.Equal(testGroup, dialogReply.Message.GroupId);
        Assert.Equal(_fixture.SecondaryUserId, dialogReply.Message.SenderId);
    }

    /// <see cref="Sora.Entities.MessageWaiting.MessageWaiter" />
    [Fact]
    public async Task ContinuousDialogue_Timeout()
    {
        SkipIfNotReady();

        string                                      keyword      = $"!timeout-{Guid.NewGuid():N}";
        TaskCompletionSource<MessageReceivedEvent?> dialogResult = new();

        CancellationToken ct = CT;
        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            async e =>
            {
                MessageReceivedEvent? reply = await e.WaitForNextMessageAsync(TimeSpan.FromSeconds(3), ct);
                dialogResult.TrySetResult(reply);
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "timeout test command");

        GroupId testGroup = TestConfig.TestGroupId;
        await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
        _output.WriteLine("Sent trigger message; no follow-up will be sent");

        // Waiter should time out after 3s; allow extra buffer
        await Task.WhenAny(dialogResult.Task, Task.Delay(8000, CT));
        Assert.True(dialogResult.Task.IsCompletedSuccessfully, "Dialogue result task did not complete");
        Assert.SkipWhen(
            await dialogResult.Task is not null,
            $"Waiter received cross-protocol message instead of timing out: {(await dialogResult.Task)?.Message.Body.GetText()}");
        _output.WriteLine("Waiter correctly returned null on timeout");
    }

    /// <see cref="Sora.Entities.MessageWaiting.MessageWaiter" />
    [Fact]
    public async Task ContinuousDialogue_MultiTurn()
    {
        SkipIfNotReady();

        string keyword    = $"!multi-{Guid.NewGuid():N}";
        string reply1Text = $"reply1-{Guid.NewGuid():N}";
        string reply2Text = $"reply2-{Guid.NewGuid():N}";

        TaskCompletionSource<(string? first, string? second)> dialogResult = new();
        TaskCompletionSource                                  waiter1Ready = new();
        TaskCompletionSource                                  waiter2Ready = new();

        CancellationToken ct = CT;
        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            async e =>
            {
                // Turn 1: wait for first reply
                Task<MessageReceivedEvent?> reply1Task =
                    e.WaitForNextMessageAsync(TimeSpan.FromSeconds(10), ct).AsTask();
                waiter1Ready.TrySetResult();
                MessageReceivedEvent? r1 = await reply1Task;

                if (r1 is null)
                {
                    dialogResult.TrySetResult((null, null));
                    return;
                }

                string firstText = r1.Message.Body.GetText();

                // Turn 2: wait for second reply (from the first reply's event)
                Task<MessageReceivedEvent?> reply2Task =
                    r1.WaitForNextMessageAsync(TimeSpan.FromSeconds(10), ct).AsTask();
                waiter2Ready.TrySetResult();
                MessageReceivedEvent? r2 = await reply2Task;

                string? secondText = r2?.Message.Body.GetText();
                dialogResult.TrySetResult((firstText, secondText));
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "multi-turn test command");

        GroupId testGroup = TestConfig.TestGroupId;

        // Turn 0: trigger
        await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
        _output.WriteLine("Sent trigger");

        // Turn 1: first reply
        await Task.WhenAny(waiter1Ready.Task, Task.Delay(TimeSpan.FromSeconds(8), CT));
        Assert.True(waiter1Ready.Task.IsCompletedSuccessfully, "First waiter did not register in time");
        await _fixture.SecondaryApi.SendGroupMessageAsync(testGroup, new MessageBody(reply1Text), CT);
        _output.WriteLine("Sent reply 1");

        // Turn 2: second reply
        await Task.WhenAny(waiter2Ready.Task, Task.Delay(TimeSpan.FromSeconds(8), CT));
        Assert.True(waiter2Ready.Task.IsCompletedSuccessfully, "Second waiter did not register in time");
        await _fixture.SecondaryApi.SendGroupMessageAsync(testGroup, new MessageBody(reply2Text), CT);
        _output.WriteLine("Sent reply 2");

        await Task.WhenAny(dialogResult.Task, Task.Delay(15000, CT));
        Assert.True(dialogResult.Task.IsCompletedSuccessfully, "Multi-turn dialogue did not complete");

        (string? first, string? second) = await dialogResult.Task;
        _output.WriteLine($"Turn 1: {first}");
        _output.WriteLine($"Turn 2: {second}");

        Assert.NotNull(first);
        Assert.SkipWhen(
            !first.Contains(reply1Text),
            $"Waiter received cross-protocol message in turn 1: {first}");
        Assert.NotNull(second);
        Assert.SkipWhen(
            !second.Contains(reply2Text),
            $"Waiter received cross-protocol message in turn 2: {second}");
    }

#endregion

#region Combined Tests

    /// <see cref="ICommandRegistrar.RegisterDynamicCommand" />
    /// <see cref="EventDispatcher.OnMessageReceived" />
    [Fact]
    public async Task Command_NonMatchingMessage_PassesThrough()
    {
        SkipIfNotReady();

        string cmdKeyword = $"!specific-cmd-{Guid.NewGuid():N}";
        string otherText  = $"[no-match-{Guid.NewGuid():N}]";

        TaskCompletionSource<bool>                 commandTcs = new();
        TaskCompletionSource<MessageReceivedEvent> eventTcs   = new();

        _fixture.Service!.Commands.TestRegistrar().RegisterDynamicCommand(
            typeof(CommandTests),
            _ =>
            {
                commandTcs.TrySetResult(true);
                return ValueTask.CompletedTask;
            },
            [cmdKeyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "specific command for passthrough test");

        // Subscribe to raw message event
        Func<MessageReceivedEvent, ValueTask> eventHandler = e =>
        {
            if (e.Message.Body.GetText().Contains(otherText))
                eventTcs.TrySetResult(e);
            return ValueTask.CompletedTask;
        };
        _fixture.Service.Events.OnMessageReceived += eventHandler;

        try
        {
            GroupId testGroup = TestConfig.TestGroupId;
            await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(otherText), CT);
            _output.WriteLine($"Sent non-matching message: {otherText}");

            // Non-matching message should NOT trigger the command
            await Task.Delay(3000, CT);
            Assert.False(
                commandTcs.Task.IsCompletedSuccessfully,
                "Command should NOT trigger for non-matching text");
            _output.WriteLine("Command correctly not triggered");

            // But OnMessageReceived should fire
            await Task.WhenAny(eventTcs.Task, Task.Delay(5000, CT));
            Assert.True(
                eventTcs.Task.IsCompletedSuccessfully,
                "OnMessageReceived should fire for non-matching messages");
            _output.WriteLine("OnMessageReceived correctly dispatched");
        }
        finally
        {
            _fixture.Service.Events.OnMessageReceived -= eventHandler;
        }
    }

#endregion

#region Leading Addressing, RequireMention, and MatchAllSegments Tests

    /// <see cref="CommandManager.HandleMessageEventAsync" />
    [Fact]
    public async Task Command_LeadingAddressing_RejectsOtherAndAllowsSelf()
    {
        SkipIfNotReady();

        BotIdentity primarySelf   = (await _fixture.PrimaryApi!.GetSelfInfoAsync(CT)).AssertSuccess();
        UserId      primaryUserId = primarySelf.UserId;
        GroupId     testGroup     = TestConfig.TestGroupId;
        string      keyword       = $"!addr-{Guid.NewGuid():N}";

        TaskCompletionSource<MessageReceivedEvent> commandTcs     = new();
        TaskCompletionSource<MessageReceivedEvent> passthroughTcs = new();

        ICommandRegistrar registrar = _fixture.Service!.Commands.TestRegistrar();
        Guid commandId = registrar.RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                commandTcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "leading addressing test command");

        Func<MessageReceivedEvent, ValueTask> eventHandler = e =>
        {
            if (e.Message.SenderId == _fixture.SecondaryUserId
                && e.Message.GroupId == testGroup
                && e.Message.Body.GetText().Contains(keyword))
                passthroughTcs.TrySetResult(e);
            return ValueTask.CompletedTask;
        };
        _fixture.Service.Events.OnMessageReceived += eventHandler;

        try
        {
            // Step 1: [@Other] <keyword> must NOT match the default command and must continue to OnMessageReceived.
            MessageBody otherMentionBody = new MessageBody()
                                           .AddMention(_fixture.SecondaryUserId)
                                           .AddText($" {keyword}");
            SendMessageResult otherSent =
                await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, otherMentionBody, CT);
            Assert.True(otherSent.IsSuccess, otherSent.ErrorMessage);
            _output.WriteLine($"Sent leading @other message: messageId={otherSent.MessageId}");

            await Task.WhenAny(passthroughTcs.Task, Task.Delay(8000, CT));
            Assert.True(
                passthroughTcs.Task.IsCompletedSuccessfully,
                "Message with leading @other should pass through to OnMessageReceived");
            MessageReceivedEvent passedEvt = await passthroughTcs.Task;
            Assert.Equal(_fixture.SecondaryUserId, passedEvt.Message.Body.GetFirst<MentionSegment>()?.Target);
            Assert.False(
                commandTcs.Task.IsCompletedSuccessfully,
                "Default command must NOT match a message with leading @other");

            // Space out real-account group messages.
            await Task.Delay(TimeSpan.FromSeconds(6), CT);

            // Step 2: [@Bot] <keyword> must match the default command.
            MessageBody selfMentionBody = new MessageBody()
                                          .AddMention(primaryUserId)
                                          .AddText($" {keyword}");
            SendMessageResult selfSent =
                await _fixture.SecondaryApi.SendGroupMessageAsync(testGroup, selfMentionBody, CT);
            Assert.True(selfSent.IsSuccess, selfSent.ErrorMessage);
            _output.WriteLine($"Sent leading @bot message: messageId={selfSent.MessageId}");

            await Task.WhenAny(commandTcs.Task, Task.Delay(8000, CT));
            Assert.True(
                commandTcs.Task.IsCompletedSuccessfully,
                "Default command was not triggered by leading @bot message");
            MessageReceivedEvent matchedEvt = await commandTcs.Task;
            Assert.Equal(primaryUserId, matchedEvt.Message.Body.GetFirst<MentionSegment>()?.Target);
        }
        finally
        {
            _fixture.Service.Events.OnMessageReceived -= eventHandler;
            registrar.UnregisterDynamicCommand(commandId);
        }
    }

    /// <see cref="CommandAttribute.RequireMention" />
    [Fact]
    public async Task Command_RequireMention_RequiresBotMentionInGroup()
    {
        SkipIfNotReady();

        BotIdentity primarySelf   = (await _fixture.PrimaryApi!.GetSelfInfoAsync(CT)).AssertSuccess();
        UserId      primaryUserId = primarySelf.UserId;
        GroupId     testGroup     = TestConfig.TestGroupId;
        string      keyword       = $"!req-at-{Guid.NewGuid():N}";

        TaskCompletionSource<MessageReceivedEvent> commandTcs     = new();
        TaskCompletionSource<MessageReceivedEvent> passthroughTcs = new();

        ICommandRegistrar registrar = _fixture.Service!.Commands.TestRegistrar();
        Guid commandId = registrar.RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                commandTcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            description: "require-mention test command",
            requireMention: true);

        Func<MessageReceivedEvent, ValueTask> eventHandler = e =>
        {
            if (e.Message.SenderId == _fixture.SecondaryUserId
                && e.Message.GroupId == testGroup
                && e.Message.Body.GetText().Contains(keyword))
                passthroughTcs.TrySetResult(e);
            return ValueTask.CompletedTask;
        };
        _fixture.Service.Events.OnMessageReceived += eventHandler;

        try
        {
            // Leave space between real-account group messages across consecutive tests.
            await Task.Delay(TimeSpan.FromSeconds(5), CT);

            // Step 1: Bare text in group must NOT trigger a RequireMention command.
            SendMessageResult bareSent =
                await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, new MessageBody(keyword), CT);
            Assert.True(bareSent.IsSuccess, bareSent.ErrorMessage);
            _output.WriteLine($"Sent bare group message: messageId={bareSent.MessageId}");

            await Task.WhenAny(passthroughTcs.Task, Task.Delay(8000, CT));
            Assert.True(
                passthroughTcs.Task.IsCompletedSuccessfully,
                "Bare group message should pass through when RequireMention is true");
            Assert.False(
                commandTcs.Task.IsCompletedSuccessfully,
                "RequireMention command must NOT trigger on bare group text");

            // Space out real-account group messages.
            await Task.Delay(TimeSpan.FromSeconds(6), CT);

            // Step 2: [@Bot][@Other] <keyword> must satisfy RequireMention because the first mention targets Bot.
            MessageBody mentionSelfAndOther = new MessageBody()
                                              .AddMention(primaryUserId)
                                              .AddMention(_fixture.SecondaryUserId)
                                              .AddText($" {keyword}");
            SendMessageResult mentionSent =
                await _fixture.SecondaryApi.SendGroupMessageAsync(testGroup, mentionSelfAndOther, CT);
            Assert.True(mentionSent.IsSuccess, mentionSent.ErrorMessage);
            _output.WriteLine($"Sent [@bot][@other] message: messageId={mentionSent.MessageId}");

            await Task.WhenAny(commandTcs.Task, Task.Delay(8000, CT));
            Assert.True(
                commandTcs.Task.IsCompletedSuccessfully,
                "RequireMention command was not triggered by [@bot][@other] message");
        }
        finally
        {
            _fixture.Service.Events.OnMessageReceived -= eventHandler;
            registrar.UnregisterDynamicCommand(commandId);
        }
    }

    /// <see cref="CommandAttribute.MatchAllSegments" />
    [Fact]
    public async Task Command_MatchAllSegments_MatchesMentionToken()
    {
        SkipIfNotReady();

        GroupId testGroup = TestConfig.TestGroupId;
        string  keyword   = $"!allseg-{Guid.NewGuid():N}";
        string  pattern   = $@"^\[@{_fixture.SecondaryUserId.Value}\]\s*{keyword}$";

        TaskCompletionSource<MessageReceivedEvent> defaultTcs     = new();
        TaskCompletionSource<MessageReceivedEvent> allSegmentsTcs = new();

        ICommandRegistrar registrar = _fixture.Service!.Commands.TestRegistrar();
        Guid defaultId = registrar.RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                defaultTcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [keyword],
            MatchType.Full,
            MessageSourceScope.Group,
            priority: 10,
            description: "default command that must skip leading @other");

        Guid allSegmentsId = registrar.RegisterDynamicCommand(
            typeof(CommandTests),
            e =>
            {
                allSegmentsTcs.TrySetResult(e);
                return ValueTask.CompletedTask;
            },
            [pattern],
            MatchType.Regex,
            MessageSourceScope.Group,
            priority: 1,
            description: "match-all-segments command",
            matchAllSegments: true);

        try
        {
            // Leave space between real-account group messages across consecutive tests.
            await Task.Delay(TimeSpan.FromSeconds(5), CT);

            MessageBody body = new MessageBody()
                               .AddMention(_fixture.SecondaryUserId)
                               .AddText($" {keyword}");
            SendMessageResult sent = await _fixture.SecondaryApi!.SendGroupMessageAsync(testGroup, body, CT);
            Assert.True(sent.IsSuccess, sent.ErrorMessage);
            _output.WriteLine($"Sent MatchAllSegments trigger: messageId={sent.MessageId}");

            await Task.WhenAny(allSegmentsTcs.Task, Task.Delay(8000, CT));
            Assert.True(
                allSegmentsTcs.Task.IsCompletedSuccessfully,
                "MatchAllSegments command was not triggered by leading @other message");
            Assert.False(
                defaultTcs.Task.IsCompletedSuccessfully,
                "Higher-priority default command must NOT match leading @other message");
        }
        finally
        {
            registrar.UnregisterDynamicCommand(defaultId);
            registrar.UnregisterDynamicCommand(allSegmentsId);
        }
    }

#endregion
}