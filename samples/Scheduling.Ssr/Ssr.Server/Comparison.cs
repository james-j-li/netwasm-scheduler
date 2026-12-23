using System.Diagnostics;

namespace Ssr;

/// <summary>
/// What <c>/compare</c> asks of the server for the pages it loads in its frames, through a cookie that it sets only while it
/// measures. <c>fresh</c>: send every file whole, as to a first visitor. <c>4g</c>: answer 85 ms later and at 9 Mbps, as
/// bench/firstpaint.mjs has Chromium do. The speed is per answer, not shared between them; the Wasm module is nearly all of
/// the download, so the times come out close to the benchmark's.
/// </summary>
internal static class Comparison
{
    private const string Cookie = "ssr-compare";
    private const int LatencyMs = 85;
    private const double BytesPerMs = 9_000_000 / 8.0 / 1000;

    /// <summary>Goes before response compression, so that what is slowed down is what goes over the wire.</summary>
    public static void UseComparison(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (!context.Request.Cookies.TryGetValue(Cookie, out var asked))
        {
            await next(context);
            return;
        }

        var wishes = asked.Split('.');
        if (wishes.Contains("fresh"))
        {
            // Every file is served with no-cache, so the browser asks; without its ETag it gets the file, not a 304.
            context.Request.Headers.Remove("If-None-Match");
            context.Request.Headers.Remove("If-Modified-Since");
        }

        if (wishes.Contains("4g"))
        {
            await Task.Delay(LatencyMs, context.RequestAborted);
            context.Response.Body = new PacedStream(context.Response.Body, BytesPerMs);
        }

        await next(context);
    });

    /// <summary>Passes writes on no faster than the given speed, counted from the first one.</summary>
    private sealed class PacedStream(Stream inner, double bytesPerMs) : Stream
    {
        private const int Chunk = 16 * 1024;
        private readonly Stopwatch _clock = new();
        private long _sent;

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _clock.Start();
            while (!buffer.IsEmpty)
            {
                var part = buffer[..Math.Min(Chunk, buffer.Length)];
                await inner.WriteAsync(part, cancellationToken);
                await inner.FlushAsync(cancellationToken);
                buffer = buffer[part.Length..];
                _sent += part.Length;
                var ahead = _sent / bytesPerMs - _clock.Elapsed.TotalMilliseconds;
                if (ahead >= 1)
                {
                    await Task.Delay((int)ahead, cancellationToken);
                }
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
