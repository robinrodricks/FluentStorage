using System.Net;
using System.Net.Http;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using FluentStorage.Azure.Blobs.Storage;

namespace FluentStorage.Tests.Unit.Storage;

public class AzureBlobStoreDirectoryExistsTests {

	[Theory]
	[InlineData("documents", null, "folder", true)]
	[InlineData("documents", null, "fold", false)]
	[InlineData("documents", null, "missing", false)]
	[InlineData("documents", null, "", true)]
	[InlineData("documents", "base", "sub", true)]
	[InlineData("documents", "base", "folder", false)]
	[InlineData(null, null, "documents/folder", true)]
	[InlineData(null, null, "documents/fold", false)]
	[InlineData(null, null, "documents", true)]
	[InlineData(null, null, "missing/folder", false)]
	[InlineData("documents", null, "empty", true)]
	public async Task DirectoryExists_ReturnsWhetherTheFolderHasBlobs(string containerName, string blobPrefix, string path, bool expected) {
		var store = new AzureBlobStore(CreateClient("folder/file", "base/sub/file"), "account", containerName: containerName, blobPrefix: blobPrefix);

		Assert.Equal(expected, await store.DirectoryExists(path));
	}

	private static BlobServiceClient CreateClient(params string[] blobs) {
		var options = new BlobClientOptions { Transport = new HttpClientTransport(new HttpClient(new FakeContainer(blobs))) };
		return new BlobServiceClient(new Uri("https://account.blob.core.windows.net"), options);
	}

	/// <summary>
	/// Answers the requests for one container named "documents", which also has an empty folder named "empty"
	/// as an account with a hierarchical namespace stores it.
	/// </summary>
	private sealed class FakeContainer(string[] blobs) : HttpMessageHandler {

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			if (request.RequestUri.AbsolutePath != "/documents") {
				return Task.FromResult(BlobOrContainer(request.RequestUri.AbsolutePath));
			}

			string prefix = request.RequestUri.Query.Split('?', '&').SingleOrDefault(p => p.StartsWith("prefix="));
			prefix = prefix == null ? "" : Uri.UnescapeDataString(prefix.Substring(7));
			string items = string.Concat(blobs.Where(b => b.StartsWith(prefix)).Select(b => $"<Blob><Name>{b}</Name><Properties /></Blob>"));

			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
				Content = new StringContent(
					$"<EnumerationResults ServiceEndpoint=\"https://account.blob.core.windows.net/\" ContainerName=\"documents\"><Blobs>{items}</Blobs><NextMarker /></EnumerationResults>",
					Encoding.UTF8, "application/xml")
			});
		}

		private static HttpResponseMessage BlobOrContainer(string path) {
			if (path == "/documents/empty") {
				var folder = new HttpResponseMessage(HttpStatusCode.OK);
				folder.Headers.Add("x-ms-meta-hdi_isfolder", "true");
				return folder;
			}

			var notFound = new HttpResponseMessage(HttpStatusCode.NotFound);
			notFound.Headers.Add("x-ms-error-code", path.StartsWith("/documents/") ? "BlobNotFound" : "ContainerNotFound");
			return notFound;
		}
	}
}
