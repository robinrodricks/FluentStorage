using System.Net;
using System.Net.Http;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using FluentStorage.Azure.Blobs.Storage;

namespace FluentStorage.Tests.Unit.Storage;

public class AzureBlobStoreDeleteTests {

	[Theory]
	[InlineData("documents", "report")]
	[InlineData(null, "documents/report")]
	public async Task DeleteObject_MissingBlob_KeepsBlobsStartingWithTheSameName(string containerName, string path) {
		var service = new FakeBlobService("report-2025.csv", "report/january.csv", "reports/january.csv");
		var store = new AzureBlobStore(service.CreateClient(), "account", containerName: containerName);

		await store.DeleteObject(path);

		Assert.Equal(new[] { "report-2025.csv", "reports/january.csv" }, service.Blobs);
	}

	[Theory]
	[InlineData("documents", "archive")]
	[InlineData(null, "documents/archive")]
	public async Task DeleteDirectory_KeepsBlobsOutsideTheFolder(string containerName, string path) {
		var service = new FakeBlobService("archive/budget/2025.csv", "budget/2026.csv", "budget.csv");
		var store = new AzureBlobStore(service.CreateClient(), "account", containerName: containerName);

		await store.DeleteDirectory(path, true);

		Assert.Equal(new[] { "budget/2026.csv", "budget.csv" }, service.Blobs);
	}

	[Fact]
	public async Task DeleteObject_MissingContainer_DoesNotThrow() {
		var service = new FakeBlobService("report");
		var store = new AzureBlobStore(service.CreateClient(), "account");

		await store.DeleteObject("missing/report");

		Assert.Equal(new[] { "report" }, service.Blobs);
	}

	[Fact]
	public async Task DeleteObject_ExistingBlob_DeletesOnlyThatBlob() {
		var service = new FakeBlobService("report", "report-2025.csv");
		var store = new AzureBlobStore(service.CreateClient(), "account", containerName: "documents");

		await store.DeleteObject("report");

		Assert.Equal(new[] { "report-2025.csv" }, service.Blobs);
	}

	[Theory]
	[InlineData("documents", "a", "a/b")]
	[InlineData(null, "documents/a", "documents/a/b")]
	public async Task ListObjects_RecurseBelowAFolder_ReturnsFullFolderPaths(string containerName, string folderPath, string expected) {
		var store = new AzureBlobStore(new FakeBlobService("a/b/file").CreateClient(), "account", containerName: containerName);

		List<StoreObject> objects = await store.ListObjects(new StorageListOptions { FolderPath = folderPath, Recurse = true });

		StoreObject folder = Assert.Single(objects, o => o.IsFolder);
		Assert.Equal(expected, StoragePath.Normalize(folder.FullPath));
	}

	/// <summary>
	/// Answers the requests a delete makes, for one container named "documents".
	/// </summary>
	private sealed class FakeBlobService : HttpMessageHandler {
		private const string ContainerPath = "/documents";

		public FakeBlobService(params string[] blobs) {
			Blobs = blobs.ToList();
		}

		public List<string> Blobs { get; }

		public BlobServiceClient CreateClient() {
			var options = new BlobClientOptions { Transport = new HttpClientTransport(new HttpClient(this)) };
			return new BlobServiceClient(new Uri("https://account.blob.core.windows.net"), options);
		}

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			string path = Uri.UnescapeDataString(request.RequestUri.AbsolutePath);

			if (path == ContainerPath)
				return Task.FromResult(request.RequestUri.Query.Contains("comp=list") ? List(request) : new HttpResponseMessage(HttpStatusCode.OK));

			if (request.Method == HttpMethod.Delete && Blobs.Remove(path.Substring(ContainerPath.Length + 1)))
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted));

			var notFound = new HttpResponseMessage(HttpStatusCode.NotFound);
			notFound.Headers.Add("x-ms-error-code", path.StartsWith(ContainerPath) ? "BlobNotFound" : "ContainerNotFound");
			return Task.FromResult(notFound);
		}

		private HttpResponseMessage List(HttpRequestMessage request) {
			string prefix = Uri.UnescapeDataString(request.RequestUri.Query.Split('?', '&').Single(p => p.StartsWith("prefix=")).Substring(7));
			string blobs = string.Concat(Blobs.Where(b => b.StartsWith(prefix)).Select(b => $"<Blob><Name>{b}</Name><Properties /></Blob>"));

			return new HttpResponseMessage(HttpStatusCode.OK) {
				Content = new StringContent(
					$"<EnumerationResults ServiceEndpoint=\"https://account.blob.core.windows.net/\" ContainerName=\"documents\"><Blobs>{blobs}</Blobs><NextMarker /></EnumerationResults>",
					Encoding.UTF8, "application/xml")
			};
		}
	}
}
