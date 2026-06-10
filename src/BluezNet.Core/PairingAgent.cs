using Tmds.DBus.Protocol;

namespace BluezNet.Core;

/// <summary>
/// Our exported <c>org.bluez.Agent1</c>, hand-written as an
/// <see cref="IMethodHandler"/> so we have precise control over success/error
/// replies (rejecting a pairing must return <c>org.bluez.Error.Rejected</c>).
/// BlueZ calls back into this object while pairing authenticated devices; every
/// decision is delegated to an <see cref="IPairingCallbacks"/>.
/// </summary>
public sealed class PairingAgent : IMethodHandler
{
    /// <summary>The path we export the agent at and register with the AgentManager.</summary>
    public const string AgentPath = "/org/blueznet/agent";

    private const string AgentInterface = "org.bluez.Agent1";
    private const string ErrorRejected = "org.bluez.Error.Rejected";
    private const string ErrorCanceled = "org.bluez.Error.Canceled";

    private readonly IPairingCallbacks _callbacks;

    public PairingAgent(IPairingCallbacks callbacks)
    {
        _callbacks = callbacks;
    }

    public string Path => AgentPath;

    // All callbacks may block on user input, so always handle asynchronously.
    public bool RunMethodHandlerSynchronously(Message message) => false;

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;

        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml(new[] { (ReadOnlyMemory<byte>)IntrospectXml });
            return;
        }

        if (!request.InterfaceAsString.AsSpan().SequenceEqual(AgentInterface))
        {
            ReplyError(context, "org.freedesktop.DBus.Error.UnknownInterface", request.InterfaceAsString ?? "");
            return;
        }

        try
        {
            switch (request.MemberAsString)
            {
                case "Release":
                    ReplyEmpty(context);
                    break;

                case "RequestPinCode":
                {
                    var device = ReadDevice(request);
                    var pin = await _callbacks.RequestPinCodeAsync(device);
                    ReplyString(context, pin);
                    break;
                }

                case "DisplayPinCode":
                {
                    var reader = request.GetBodyReader();
                    var device = reader.ReadObjectPathAsString();
                    var pin = reader.ReadString();
                    await _callbacks.DisplayPinCodeAsync(device, pin);
                    ReplyEmpty(context);
                    break;
                }

                case "RequestPasskey":
                {
                    var device = ReadDevice(request);
                    var passkey = await _callbacks.RequestPasskeyAsync(device);
                    ReplyUInt32(context, passkey);
                    break;
                }

                case "DisplayPasskey":
                {
                    var reader = request.GetBodyReader();
                    var device = reader.ReadObjectPathAsString();
                    var passkey = reader.ReadUInt32();
                    var entered = reader.ReadUInt16();
                    await _callbacks.DisplayPasskeyAsync(device, passkey, entered);
                    ReplyEmpty(context);
                    break;
                }

                case "RequestConfirmation":
                {
                    var reader = request.GetBodyReader();
                    var device = reader.ReadObjectPathAsString();
                    var passkey = reader.ReadUInt32();
                    if (await _callbacks.RequestConfirmationAsync(device, passkey))
                        ReplyEmpty(context);
                    else
                        ReplyError(context, ErrorRejected, "Passkey confirmation was rejected.");
                    break;
                }

                case "RequestAuthorization":
                {
                    var device = ReadDevice(request);
                    if (await _callbacks.RequestAuthorizationAsync(device))
                        ReplyEmpty(context);
                    else
                        ReplyError(context, ErrorRejected, "Pairing authorization was rejected.");
                    break;
                }

                case "AuthorizeService":
                {
                    var reader = request.GetBodyReader();
                    var device = reader.ReadObjectPathAsString();
                    var uuid = reader.ReadString();
                    if (await _callbacks.AuthorizeServiceAsync(device, uuid))
                        ReplyEmpty(context);
                    else
                        ReplyError(context, ErrorRejected, $"Service {uuid} authorization was rejected.");
                    break;
                }

                case "Cancel":
                    _callbacks.Cancel();
                    ReplyEmpty(context);
                    break;

                default:
                    ReplyError(context, "org.freedesktop.DBus.Error.UnknownMethod",
                        $"Agent1 has no method '{request.MemberAsString}'.");
                    break;
            }
        }
        catch (Exception ex)
        {
            // Never leave BlueZ waiting: turn any failure into a Canceled error reply.
            if (!context.ReplySent)
                ReplyError(context, ErrorCanceled, ex.Message);
        }
    }

    private static string ReadDevice(Message request)
    {
        var reader = request.GetBodyReader();
        return reader.ReadObjectPathAsString();
    }

    private static void ReplyEmpty(MethodContext context)
    {
        if (context.NoReplyExpected) return;
        var writer = context.CreateReplyWriter(null);
        context.Reply(writer.CreateMessage());
        writer.Dispose();
    }

    private static void ReplyString(MethodContext context, string value)
    {
        if (context.NoReplyExpected) return;
        var writer = context.CreateReplyWriter("s");
        writer.WriteString(value);
        context.Reply(writer.CreateMessage());
        writer.Dispose();
    }

    private static void ReplyUInt32(MethodContext context, uint value)
    {
        if (context.NoReplyExpected) return;
        var writer = context.CreateReplyWriter("u");
        writer.WriteUInt32(value);
        context.Reply(writer.CreateMessage());
        writer.Dispose();
    }

    private static void ReplyError(MethodContext context, string errorName, string message)
    {
        if (!context.NoReplyExpected)
            context.ReplyError(errorName, message);
    }

    // Minimal introspection for the agent object (BlueZ does not require it).
    private static readonly byte[] IntrospectXml =
        """
        <interface name="org.bluez.Agent1">
          <method name="Release"/>
          <method name="RequestPinCode"><arg type="o" direction="in"/><arg type="s" direction="out"/></method>
          <method name="DisplayPinCode"><arg type="o" direction="in"/><arg type="s" direction="in"/></method>
          <method name="RequestPasskey"><arg type="o" direction="in"/><arg type="u" direction="out"/></method>
          <method name="DisplayPasskey"><arg type="o" direction="in"/><arg type="u" direction="in"/><arg type="q" direction="in"/></method>
          <method name="RequestConfirmation"><arg type="o" direction="in"/><arg type="u" direction="in"/></method>
          <method name="RequestAuthorization"><arg type="o" direction="in"/></method>
          <method name="AuthorizeService"><arg type="o" direction="in"/><arg type="s" direction="in"/></method>
          <method name="Cancel"/>
        </interface>
        """u8.ToArray();
}