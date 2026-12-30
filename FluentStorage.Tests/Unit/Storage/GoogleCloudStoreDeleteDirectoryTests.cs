using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using FluentStorage.Exceptions;
using FluentStorage.GCP.Storage;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Storage.V1;

namespace FluentStorage.Tests.Unit.Storage;

public class GoogleCloudStoreDeleteDirectoryTests {

	[Theory]
	[InlineData("folder/", "folder/file")]
	[InlineData("folder/", "folder/subfolder/file")]
	[InlineData("folder/subfolder/file")]
	public async Task DeleteDirectory_NotRecursive_FolderNotEmpty_ThrowsAndDeletesNothing(params string[] names) {
		var bucket = new FakeBucket(names);

		await Assert.ThrowsAsync<StorageException>(() => bucket.CreateStore().DeleteDirectory("folder", false));

		Assert.Equal(names, bucket.Objects);
	}

	[Fact]
	public async Task DeleteDirectory_NotRecursive_EmptyFolder_DeletesThePlaceholder() {
		var bucket = new FakeBucket("folder/", "other/file");

		await bucket.CreateStore().DeleteDirectory("folder", false);

		Assert.Equal(new[] { "other/file" }, bucket.Objects);
	}

	[Fact]
	public async Task DeleteDirectory_Recursive_DeletesEverythingInTheFolder() {
		var bucket = new FakeBucket("folder/", "folder/file", "folder/subfolder/file", "other/file");

		await bucket.CreateStore().DeleteDirectory("folder", true);

		Assert.Equal(new[] { "other/file" }, bucket.Objects);
	}

	/// <summary>
	/// Answers the list and delete requests for one bucket.
	/// </summary>
	private sealed class FakeBucket : HttpMessageHandler {

		public FakeBucket(params string[] objects) {
			Objects = objects.ToList();
		}

		public List<string> Objects { get; }

		public GoogleCloudStore CreateStore() {
			using RSA rsa = RSA.Create(2048);
			GoogleCredential credential = GoogleCredential.FromServiceAccountCredential(new ServiceAccountCredential(
				new ServiceAccountCredential.Initializer("test@test.invalid") { Key = rsa }));
			var store = new GoogleCloudStore("bucket", credential);

			// the store creates its own client, so replace it by one that does not use the network
			typeof(GoogleCloudStore)
				.GetField("_client", BindingFlags.Instance | BindingFlags.NonPublic)
				.SetValue(store, new StorageClientBuilder {
					UnauthenticatedAccess = true,
					HttpClientFactory = new FakeHttpClientFactory(this)
				}.Build());
			return store;
		}

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			string path = request.RequestUri.AbsolutePath;

			if (request.Method == HttpMethod.Delete) {
				bool deleted = Objects.Remove(Uri.UnescapeDataString(path.Substring(path.LastIndexOf('/') + 1)));
				return Task.FromResult(new HttpResponseMessage(deleted ? HttpStatusCode.NoContent : HttpStatusCode.NotFound));
			}

			Dictionary<string, string> query = request.RequestUri.Query.TrimStart('?').Split('&')
				.Select(p => p.Split('='))
				.ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
			string prefix = query.GetValueOrDefault("prefix", "");
			bool delimited = query.ContainsKey("delimiter");

			var items = Objects
				.Where(o => o.StartsWith(prefix))
				.Where(o => !delimited || !o.Substring(prefix.Length).Contains('/'))
				.Select(o => new { name = o, bucket = "bucket" });
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
				Content = new StringContent(JsonSerializer.Serialize(new { items }), Encoding.UTF8, "application/json")
			});
		}
	}

	private sealed class FakeHttpClientFactory(HttpMessageHandler handler) : Google.Apis.Http.HttpClientFactory {
		protected override HttpMessageHandler CreateHandler(Google.Apis.Http.CreateHttpClientArgs args) => handler;
	}
}
