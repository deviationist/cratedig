// <copyright file="CappedStream.cs" company="Robert S.">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) 2026 Robert S.
//   │
//   │ This program is free software: you can redistribute it and/or modify
//   │ it under the terms of the GNU Affero General Public License as published
//   │ by the Free Software Foundation, version 3.
//   │
//   │ This program is distributed in the hope that it will be useful,
//   │ but WITHOUT ANY WARRANTY; without even the implied warranty of
//   │ MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   │ GNU Affero General Public License for more details.
//   │
//   │ You should have received a copy of the GNU Affero General Public License
//   │ along with this program.  If not, see https://www.gnu.org/licenses/.
//   │
//   │ This program is distributed with Additional Terms pursuant to Section 7
//   │ of the AGPLv3.  See the LICENSE file in the root directory of this
//   │ project for the complete terms and conditions.
//   │
//   │ https://slskd.org
//   │
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd.Player.Previews;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
///     A write-only stream that passes on the first <see cref="Limit"/> bytes written to it and drops the rest, and
///     keeps the first few kilobytes in memory to judge the file by.
/// </summary>
/// <remarks>
///     <para>
///         What a preview's transfer writes into. Soulseek sends a file to its end, and the transfer is stopped once
///         the limit is reached; what arrives between the two is dropped here, so the file on disk is never larger
///         than the limit whatever the timing.
///     </para>
///     <para>
///         <see cref="Position"/> can be read though the stream cannot seek: Soulseek.NET reads it to report the
///         bytes transferred, in the handler for a cancelled transfer too, where a throw would replace the
///         cancellation with another error.
///     </para>
/// </remarks>
public sealed class CappedStream : Stream
{
    private readonly Stream inner;
    private readonly byte[] head;
    private readonly Action<CappedStream> written;
    private int headLength;
    private long total;

    /// <summary>
    ///     Initializes a new instance of the <see cref="CappedStream"/> class.
    /// </summary>
    /// <param name="inner">The stream the bytes go to.</param>
    /// <param name="limit">The most bytes passed on.</param>
    /// <param name="headSize">The bytes kept in memory from the start.</param>
    /// <param name="written">Called after every write, with this stream.</param>
    public CappedStream(Stream inner, long limit, int headSize = PreviewFormat.HeadSize, Action<CappedStream> written = null)
    {
        this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
        this.written = written;
        Limit = Math.Max(0, limit);
        head = new byte[Math.Max(0, headSize)];
    }

    /// <summary>
    ///     Gets the most bytes passed on.
    /// </summary>
    public long Limit { get; }

    /// <summary>
    ///     Gets the bytes passed on so far.
    /// </summary>
    public long Written => Interlocked.Read(ref total);

    /// <summary>
    ///     Gets a value indicating whether the limit has been reached.
    /// </summary>
    public bool Full => Written >= Limit;

    /// <summary>
    ///     Gets a value indicating whether the in-memory head is full.
    /// </summary>
    public bool HeadFull => headLength >= head.Length;

    /// <summary>
    ///     Gets the first bytes passed on, up to the head's size.
    /// </summary>
    public ReadOnlySpan<byte> Head => head.AsSpan(0, headLength);

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => Written;

    /// <inheritdoc/>
    public override long Position
    {
        get => Written;
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var taken = buffer[..Take(buffer.Length)];

        if (!taken.IsEmpty)
        {
            inner.Write(taken);
            Keep(taken);
        }

        written?.Invoke(this);
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var taken = buffer[..Take(buffer.Length)];

        if (!taken.IsEmpty)
        {
            await inner.WriteAsync(taken, cancellationToken);
            Keep(taken.Span);
        }

        written?.Invoke(this);
    }

    /// <inheritdoc/>
    public override void Flush() => inner.Flush();

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    // how much of a write of `length` bytes fits under the limit
    private int Take(int length) => (int)Math.Min(length, Math.Max(0, Limit - Written));

    private void Keep(ReadOnlySpan<byte> bytes)
    {
        var room = head.Length - headLength;

        if (room > 0)
        {
            var kept = bytes[..Math.Min(room, bytes.Length)];
            kept.CopyTo(head.AsSpan(headLength));
            headLength += kept.Length;
        }

        Interlocked.Add(ref total, bytes.Length);
    }
}
