namespace RemoteAccess.Common;

/// <summary>A protocol message that knows its wire type and can serialize its payload.</summary>
public interface IMessage
{
    MessageType Type { get; }

    /// <summary>Serializes only the payload (the frame header is added by <see cref="Protocol.Encode"/>).</summary>
    byte[] Serialize();
}
