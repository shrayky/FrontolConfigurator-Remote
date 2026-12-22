using System.Buffers;
using Domain.RemoteDesktop.Dto;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Protocol;
using Xunit;

namespace Domain.Tests;

public class RemoteAgentBinaryProtocolTests
{
    /// <summary>
    /// Агент читает RemoteSessionStart, где сервер шлёт и остальные поля сессии.
    /// </summary>
    [Fact]
    public void RemoteSessionStart_читает_sessionId_и_игнорирует_лишние_поля()
    {
        var protocol = new MessagePackHubProtocol();
        var sessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var serverPayload = new
        {
            sessionId,
            iceServers = new[] { new { urls = "turns:example:443?transport=tcp" } },
            controllerUserLogin = "u1",
            viewers = new[] { new { userLogin = "u1", role = "Controller" } }
        };

        var wire = protocol
            .GetMessageBytes(new InvocationMessage("RemoteSessionStart", new object?[] { serverPayload }))
            .ToArray();
        var sequence = new ReadOnlySequence<byte>(wire);

        Assert.True(protocol.TryParseMessage(ref sequence, new Binder(typeof(RemoteSessionStart)), out var message));
        var invocation = Assert.IsType<InvocationMessage>(message);
        var start = Assert.IsType<RemoteSessionStart>(invocation.Arguments[0]);
        Assert.Equal(sessionId, start.SessionId);
    }

    /// <summary>
    /// Guid в аргументах (строкой) читается в Guid и в паре с логином controller.
    /// </summary>
    [Fact]
    public void RemoteControllerChanged_читает_guid_и_логин()
    {
        var protocol = new MessagePackHubProtocol();
        var sessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");

        var wire = protocol
            .GetMessageBytes(new InvocationMessage("RemoteControllerChanged", new object?[] { sessionId, "u2" }))
            .ToArray();
        var sequence = new ReadOnlySequence<byte>(wire);

        Assert.True(protocol.TryParseMessage(ref sequence, new Binder(typeof(Guid), typeof(string)), out var message));
        var invocation = Assert.IsType<InvocationMessage>(message);
        Assert.Equal(sessionId, invocation.Arguments[0]);
        Assert.Equal("u2", invocation.Arguments[1]);
    }

    [Fact]
    public void RemoteSessionStop_читает_guid()
    {
        var protocol = new MessagePackHubProtocol();
        var sessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");

        var wire = protocol
            .GetMessageBytes(new InvocationMessage("RemoteSessionStop", new object?[] { sessionId }))
            .ToArray();
        var sequence = new ReadOnlySequence<byte>(wire);

        Assert.True(protocol.TryParseMessage(ref sequence, new Binder(typeof(Guid)), out var message));
        var invocation = Assert.IsType<InvocationMessage>(message);
        Assert.Equal(sessionId, invocation.Arguments[0]);
    }

    [Fact]
    public void RemoteJpegFrame_отправляется_на_сервер_с_camelCase_и_bin()
    {
        var protocol = new MessagePackHubProtocol();
        var sessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var frame = new RemoteJpegFrame
        {
            SessionId = sessionId,
            Width = 1280,
            Height = 720,
            Jpeg = [0xFF, 0xD8, 0xFF, 0xD9],
            CapturedAtUnixMs = 1700000000000
        };

        var wire = protocol
            .GetMessageBytes(new InvocationMessage("UploadFrame", new object?[] { frame }))
            .ToArray();
        var sequence = new ReadOnlySequence<byte>(wire);

        Assert.True(protocol.TryParseMessage(ref sequence, new Binder(typeof(RemoteJpegFrame)), out var message));
        var parsed = Assert.IsType<RemoteJpegFrame>(Assert.IsType<InvocationMessage>(message).Arguments[0]);
        Assert.Equal(sessionId, parsed.SessionId);
        Assert.Equal(frame.Jpeg, parsed.Jpeg);
        Assert.Equal(1700000000000, parsed.CapturedAtUnixMs);
    }

    private sealed class Binder : IInvocationBinder
    {
        private readonly Type[] _parameterTypes;

        public Binder(params Type[] parameterTypes) => _parameterTypes = parameterTypes;

        public IReadOnlyList<Type> GetParameterTypes(string methodName) => _parameterTypes;

        public Type GetReturnType(string invocationId) => typeof(void);

        public Type GetStreamItemType(string streamId) => typeof(object);
    }
}
