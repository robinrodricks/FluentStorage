using System;
using System.Collections.Generic;
using System.IO;
using FluentStorage.Streaming;
using Microsoft.IO;

namespace FluentStorage.Sinks;

class SinkedStream : Stream {
	private readonly Stream _parentReadStream;
	private static readonly RecyclableMemoryStreamManager _streamManager = new RecyclableMemoryStreamManager();
	private readonly RecyclableMemoryStream _ms;

	public SinkedStream(Stream parentReadStream, string fullBlobPath, params ITransformSink[] transformSinks) {
		_parentReadStream = parentReadStream ?? throw new ArgumentNullException(nameof(parentReadStream));
		_ = fullBlobPath ?? throw new ArgumentNullException(nameof(fullBlobPath));
		_ = transformSinks ?? throw new ArgumentNullException(nameof(transformSinks));
		if (!_parentReadStream.CanRead)
			throw new ArgumentException("stream is not readable", nameof(parentReadStream));

		_ms = TransformToMemoryStream(fullBlobPath, parentReadStream, transformSinks);
	}

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => _ms.Length;

	public override long Position { get => _ms.Position; set => throw new NotSupportedException(); }

	public override void Flush() => _ms.Flush();

	public override int Read(byte[] buffer, int offset, int count) =>
		_ms.Read(buffer, offset, count);

	public override long Seek(long offset, SeekOrigin origin) {
		return _ms.Seek(offset, origin);
	}

	public override void SetLength(long value) => throw new NotSupportedException();
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	private static RecyclableMemoryStream TransformToMemoryStream(string fullPath, Stream parentReadStream, ITransformSink[] sinks) {
		RecyclableMemoryStream ms = _streamManager.GetStream();

		try {
			//layer sinks and move data to memory stream

			// closing the sinks must not close the memory stream
			Stream dest = new NonCloseableStream(ms);
			var chain = new List<Stream>(sinks.Length);
			foreach (ITransformSink sink in sinks) {
				dest = sink.OpenWriteStream(fullPath, dest);
				chain.Add(dest);
			}

			parentReadStream.CopyTo(dest);

			//close all streams, as they write their last block then (cryptostreams, gzip); start with the
			//outermost one, because its last block still has to go through the others

			for (int i = chain.Count - 1; i >= 0; i--) {
				chain[i].Dispose();
			}

			//rewind pointer to the beginning
			ms.Seek(0, SeekOrigin.Begin);

			return ms;
		}
		catch {
			ms.Dispose();  //reclaim stream on any internal error
			throw;
		}
	}

	protected override void Dispose(bool disposing) {
		if (_ms != null) {
			_ms.Dispose();
		}
	}
}