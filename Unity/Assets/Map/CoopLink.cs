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
        private TcpClient connecting;
        private Task attempt;
        private readonly Func<IPAddress, bool> local;
        private readonly int limit;
        private Task<string> receive;
        private Task send = Task.CompletedTask;

        public bool Connected => peer != null;

        public CoopLink(bool host, Func<IPAddress, bool> local = null)
        {
            this.local = local;
            limit = host && local != null ? 16384 : MaxBytes;
            if (!host) return;
            listener = new TcpListener(local == null ? IPAddress.Loopback : IPAddress.Any, Port);
            listener.Start(4);
        }

        public void Dial(IPAddress address)
        {
            connecting = new TcpClient(AddressFamily.InterNetwork);
            attempt = connecting.ConnectAsync(address, Port);
        }

        public void Connect()
        {
            if (listener != null && !listener.Pending()) return;
            if (attempt != null)
            {
                if (!attempt.IsCompleted) return;
                attempt.GetAwaiter().GetResult();
                attempt = null;
                peer = connecting;
                connecting = null;
            }
            else peer = listener != null ? listener.AcceptTcpClient() : new TcpClient("127.0.0.1", Port);
            if (local != null && !local(((IPEndPoint)peer.Client.RemoteEndPoint).Address))
            {
                Disconnect();
                return;
            }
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

        private async Task<string> Read(NetworkStream stream)
        {
            var header = new byte[4];
            await Fill(stream, header).ConfigureAwait(false);
            int length = BitConverter.ToInt32(header, 0);
            if (length <= 0 || length > limit) throw new InvalidDataException("Koop frame size");
            var data = new byte[length];
            await Fill(stream, data).ConfigureAwait(false);
            return Encoding.UTF8.GetString(data);
        }

        public string Poll()
        {
            if (listener != null && listener.Pending())
            {
                var extra = listener.AcceptTcpClient();
                if (local != null) _ = RejectFull(extra);
                else extra.Dispose();
            }
            if (send.IsCompleted) send.GetAwaiter().GetResult();
            if (!receive.IsCompleted) return null;
            string message = receive.GetAwaiter().GetResult();
            receive = Read(peer.GetStream());
            return message;
        }

        private static async Task RejectFull(TcpClient extra)
        {
            using (extra)
            {
                try
                {
                    byte[] reply = { 4, 0, 0, 0, 70, 85, 76, 76 }; // framed FULL
                    await extra.GetStream().WriteAsync(reply, 0, reply.Length).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException) { }
            }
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
            connecting?.Close();
            connecting = null;
            attempt = null;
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
