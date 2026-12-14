using System.Net;
using System.Net.Http;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using Azure.Storage.Files.Shares;
using FluentStorage.Azure.Blobs.Storage;
using FluentStorage.Azure.Files.Storage;

namespace FluentStorage.Tests.Unit.Storage;

public class AzureTransferTests {
	[Theory]
	[InlineData(0)]
	[InlineData(42)]
	public async Task OpenRead_RequestsBlobPropertiesOnce(int length) {
		var handler = new StorageHandler { BlobLength = length };
		using var http = new HttpClient(handler);
		var options = new BlobClientOptions { Transport = new HttpClientTransport(http) };
		var client = new BlobServiceClient(new Uri("https://account.blob.core.windows.net"), options);
		var store = new AzureBlobStore(client, "account", containerName: "docs");

		using var stream = await store.OpenRead("file");

		Assert.Equal(length, stream.Length);
		Assert.Equal(1, handler.HeadCount);
		if (length == 0) {
			Assert.IsType<MemoryStream>(stream);
		}
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(100, true)]
	[InlineData(4 * 1024 * 1024, true)]
	[InlineData(4 * 1024 * 1024 + 1, true)]
	[InlineData(4 * 1024 * 1024 + 1, false)]
	public async Task SetObject_UploadsRemainingBytesInValidFileRanges(int length, bool seekable) {
		var handler = new StorageHandler();
		using var http = new HttpClient(handler);
		var options = new ShareClientOptions { Transport = new HttpClientTransport(http) };
		var client = new ShareServiceClient(new Uri("https://account.file.core.windows.net"), options);
		var store = new AzureFilesStore(client, "account", shareName: "docs");
		var content = new byte[length + 1];
		new Random(42).NextBytes(content);
		using var source = new MemoryStream(content) { Position = 1 };
		using var input = seekable ? (Stream)source : new NonSeekableStream(source);

		await store.SetObject("file", input);

		Assert.NotNull(handler.UploadedFile);
		Assert.True(content.AsSpan(1).SequenceEqual(handler.UploadedFile));
		Assert.True(source.CanRead);
	}

	private sealed class StorageHandler : HttpMessageHandler {
		public int BlobLength { get; init; }
		public int HeadCount { get; private set; }
		public byte[] UploadedFile { get; private set; }

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			if (request.Method == HttpMethod.Head || request.Method == HttpMethod.Get) {
				HeadCount++;
				var response = new HttpResponseMessage(HttpStatusCode.OK);
				response.Content.Headers.ContentLength = BlobLength;
				return response;
			}

			if (request.Headers.TryGetValues("x-ms-content-length", out var lengths)) {
				UploadedFile = new byte[int.Parse(lengths.Single())];
			}
			else {
				var data = await request.Content.ReadAsByteArrayAsync(cancellationToken);
				Assert.InRange(data.Length, 1, 4 * 1024 * 1024);
				var range = request.Headers.GetValues("x-ms-range").Single();
				var offset = int.Parse(range.Split('=', '-')[1]);
				data.CopyTo(UploadedFile, offset);
			}

			return new HttpResponseMessage(HttpStatusCode.Created);
		}
	}
}
