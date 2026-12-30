using System.Net;
using System.Net.Http;
using Amazon.Runtime;
using Amazon.S3;
using FluentStorage.AWS.Storage;

namespace FluentStorage.Tests.Unit.Storage;

public class S3StoreMetadataTests {
	private readonly FakeS3 _s3 = new FakeS3();

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SetObjectInfo_ChangesOnlyTheMetadata(bool fromGetObjectInfo) {
		_s3.StorageClass = "STANDARD_IA";
		using S3Store store = CreateStore();
		StoreObject info = fromGetObjectInfo ? await store.GetObjectInfo("file.json") : new StoreObject("file.json");
		info.Metadata["user"] = "me";

		await store.SetObjectInfo(info);

		Assert.Equal("me", _s3.Copied("x-amz-meta-user"));
		Assert.Equal("REPLACE", _s3.Copied("x-amz-metadata-directive"));
		Assert.Equal("STANDARD_IA", _s3.Copied("x-amz-storage-class"));
		Assert.Equal("application/json", _s3.Copied("Content-Type"));
		Assert.Equal("gzip", _s3.Copied("Content-Encoding"));
		Assert.Equal("attachment", _s3.Copied("Content-Disposition"));
		Assert.Equal("en", _s3.Copied("Content-Language"));
		Assert.Equal("max-age=60", _s3.Copied("Cache-Control"));
		Assert.Equal("Thu, 01 Jan 2032 00:00:00 GMT", _s3.Copied("Expires"));
	}

	[Fact]
	public async Task SetObjectInfo_ExpiresIsNotADate_IsNotSent() {
		_s3.Expires = "0";
		using S3Store store = CreateStore();

		await store.SetObjectInfo(new StoreObject("file.json"));

		Assert.Null(_s3.Copied("Expires"));
		Assert.DoesNotContain("expires", _s3.Copied("Authorization"));
	}

	[Fact]
	public async Task SetObjectInfo_HeadersTheObjectDoesNotHave_AreNotSent() {
		_s3.OptionalHeaders = false;
		using S3Store store = CreateStore();

		await store.SetObjectInfo(new StoreObject("file.json"));

		Assert.Equal("application/json", _s3.Copied("Content-Type"));
		Assert.Null(_s3.Copied("Content-Encoding"));
		Assert.Null(_s3.Copied("Content-Disposition"));
		Assert.Null(_s3.Copied("Content-Language"));
		Assert.Null(_s3.Copied("Cache-Control"));
		Assert.Null(_s3.Copied("Expires"));
		Assert.Null(_s3.Copied("x-amz-storage-class"));
	}

	[Fact]
	public async Task SetObjectInfo_ContentTypeProperty_ReplacesTheContentType() {
		using S3Store store = CreateStore();
		var info = new StoreObject("file.json");
		info.Properties["ContentType"] = "text/plain";

		await store.SetObjectInfo(info);

		Assert.Equal("text/plain", _s3.Copied("Content-Type"));
	}

	[Theory]
	[InlineData(null, StorageTier.Standard)]
	[InlineData("GLACIER", StorageTier.Archive)]
	public async Task GetObjectTier_ReturnsTheTier(string storageClass, StorageTier expected) {
		_s3.StorageClass = storageClass;
		using S3Store store = CreateStore();

		Assert.Equal(expected, await store.GetObjectTier("file.json"));
	}

	private S3Store CreateStore() {
		return new S3Store("access-key", "secret-key", null, "test-bucket", new AmazonS3Config {
			ServiceURL = "https://s3.test.invalid",
			AuthenticationRegion = "us-east-1",
			ForcePathStyle = true,
			HttpClientFactory = new FakeHttpClientFactory(_s3),
			MaxErrorRetry = 0
		});
	}

	private sealed class FakeHttpClientFactory(HttpMessageHandler handler) : HttpClientFactory {
		public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new HttpClient(handler, false);
		public override string GetConfigUniqueString(IClientConfig clientConfig) => null;
	}

	/// <summary>
	/// Answers the requests for one JSON object. As S3 does, it sends x-amz-storage-class only for a
	/// storage class other than STANDARD.
	/// </summary>
	private sealed class FakeS3 : HttpMessageHandler {
		public string StorageClass { get; set; }

		public string Expires { get; set; } = "Thu, 01 Jan 2032 00:00:00 GMT";

		/// <summary>Whether the object has headers besides Content-Type.</summary>
		public bool OptionalHeaders { get; set; } = true;

		private HttpRequestMessage _copy;

		/// <summary>The value of a header of the copy request.</summary>
		public string Copied(string header) {
			return _copy.Headers.TryGetValues(header, out IEnumerable<string> values) || _copy.Content.Headers.TryGetValues(header, out values)
				? string.Join(", ", values)
				: null;
		}

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") };

			if (request.Method == HttpMethod.Head) {
				response.Content = new StringContent("{}", Encoding.UTF8);
				response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
				response.Content.Headers.LastModified = DateTimeOffset.UtcNow;
				if (OptionalHeaders) {
					response.Content.Headers.TryAddWithoutValidation("Content-Encoding", "gzip");
					response.Content.Headers.TryAddWithoutValidation("Content-Disposition", "attachment");
					response.Content.Headers.TryAddWithoutValidation("Content-Language", "en");
					response.Content.Headers.TryAddWithoutValidation("Expires", Expires);
					response.Headers.TryAddWithoutValidation("Cache-Control", "max-age=60");
				}
				response.Headers.TryAddWithoutValidation("ETag", "\"99914b932bd37a50b983c5e7c90ae93b\"");
				if (StorageClass != null)
					response.Headers.Add("x-amz-storage-class", StorageClass);
			}
			else if (request.Method == HttpMethod.Put) {
				_copy = request;
				response.Content = new StringContent(
					"<CopyObjectResult><LastModified>2026-01-01T00:00:00Z</LastModified><ETag>\"99914b932bd37a50b983c5e7c90ae93b\"</ETag></CopyObjectResult>",
					Encoding.UTF8, "application/xml");
			}
			else {
				response.Content = new StringContent(
					"<AccessControlPolicy xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\"><Owner><ID>test-owner</ID></Owner><AccessControlList /></AccessControlPolicy>",
					Encoding.UTF8, "application/xml");
			}

			return Task.FromResult(response);
		}
	}
}
