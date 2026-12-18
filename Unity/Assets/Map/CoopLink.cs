using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Grimbel.Map
{
    // One local peer. Poll completed frames on the game thread, never wait on a slow reader.
    internal sealed class CoopLink : IDisposable
    {
        private const int Port = 24762;
        private const int MaxBytes = 4 * 1024 * 1024;
        private readonly TcpListener listener;
        private TcpClient peer;
        private Task<string> receive;
        private Task send = Task.CompletedTask;

        public bool Connected => peer != null;

        public CoopLink(bool host)
        {
            if (!host) return;
            listener = new TcpListener(IPAddress.Loopback, Port);
            listener.Start(1);
        }

        public void Connect()
        {
            if (listener != null && !listener.Pending()) return;
            peer = listener != null ? listener.AcceptTcpClient() : new TcpClient("127.0.0.1", Port);
            peer.NoDelay = true;
            receive = Read(peer.GetStream());
        }

        private static async Task Fill(NetworkStream stream, byte[] bytes)
        {
            int offset = 0;
            while (offset < bytes.Length)
            {
                int n = await stream.ReadAsync(bytes, offset, bytes.Length - offset).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
        }

        private static async Task<string> Read(NetworkStream stream)
        {
            var header = new byte[4];
            await Fill(stream, header).ConfigureAwait(false);
            int length = BitConverter.ToInt32(header, 0);
            if (length <= 0 || length > MaxBytes) throw new InvalidDataException("Koop frame size");
            var data = new byte[length];
            await Fill(stream, data).ConfigureAwait(false);
            return Encoding.UTF8.GetString(data);
        }

        public string Poll()
        {
            if (listener != null && listener.Pending())
                listener.AcceptTcpClient().Dispose();
            if (send.IsCompleted) send.GetAwaiter().GetResult();
            if (!receive.IsCompleted) return null;
            string message = receive.GetAwaiter().GetResult();
            receive = Read(peer.GetStream());
            return message;
        }

        public bool TrySend(string message)
        {
            if (!send.IsCompleted) return false;
            send.GetAwaiter().GetResult();
            int size = Encoding.UTF8.GetByteCount(message);
            if (size > MaxBytes) throw new InvalidDataException("Koop frame size");
            var data = new byte[4 + size];
            BitConverter.GetBytes(size).CopyTo(data, 0);
            Encoding.UTF8.GetBytes(message, 0, message.Length, data, 4);
            send = peer.GetStream().WriteAsync(data, 0, data.Length);
            return true;
        }

        public void Disconnect()
        {
            peer?.Close();
            peer = null;
            receive = null;
            send = Task.CompletedTask;
        }

        public void Dispose()
        {
            Disconnect();
            listener?.Stop();
        }
    }
}
