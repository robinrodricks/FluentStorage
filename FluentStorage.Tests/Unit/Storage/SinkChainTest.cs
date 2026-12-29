using System.IO.Compression;

namespace FluentStorage.Tests.Unit.Storage;

public class SinkChainTest {
	private const string Key = "6qg/7EgPmrK9ZY70pnECtZ40g3dDe74czSvWJ+3dj0A=";
	private const string Secret = "Ucu4aEHU6zTrgZVO+rJMyA==";

	private readonly IStore _parent = StorageFactory.InMemory();

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(100)]
	[InlineData(500_000)]
	public async Task EncryptThenGzip_Roundtrips(int length) {
		IStore store = _parent.WithSinks(new AesSymmetricEncryptionSink(Key, Secret), new GZipSink());
		await AssertRoundtrip(store, length);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(100)]
	[InlineData(500_000)]
	public async Task GzipThenEncrypt_Roundtrips(int length) {
		IStore store = _parent.WithSinks(new GZipSink(), new AesSymmetricEncryptionSink(Key, Secret));
		await AssertRoundtrip(store, length);
	}

	[Fact]
	public async Task Gzip_WritesACompleteGzipMember() {
		byte[] content = Content(1000);
		await _parent.WithGzipCompression().SetBytes("file", content);

		byte[] stored = await _parent.GetBytes("file");

		// RFC 1952: a member ends with the CRC32 and the length of the uncompressed content
		Assert.Equal(content.Length, BitConverter.ToInt32(stored, stored.Length - 4));
	}

	private static async Task AssertRoundtrip(IStore store, int length) {
		byte[] content = Content(length);
		await store.SetBytes("file", content);
		Assert.Equal(content, await store.GetBytes("file"));
	}

	private static byte[] Content(int length) {
		var content = new byte[length];
		new Random(1).NextBytes(content);
		return content;
	}
}
