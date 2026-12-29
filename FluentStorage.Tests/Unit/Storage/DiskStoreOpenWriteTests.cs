namespace FluentStorage.Tests.Unit.Storage;

public sealed class DiskStoreOpenWriteTests : IDisposable {
	private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
	private readonly IStore _store;

	public DiskStoreOpenWriteTests() {
		_store = StorageFactory.Disk(_path);
	}

	public void Dispose() {
		if (Directory.Exists(_path))
			Directory.Delete(_path, true);
	}

	[Fact]
	public async Task OpenWrite_ShorterContent_ReplacesTheWholeFile() {
		await _store.SetText("file", "previous content");

		using (Stream stream = await _store.OpenWrite("file", true)) {
			stream.Write(Encoding.UTF8.GetBytes("new"));
		}

		Assert.Equal("new", await _store.GetText("file"));
	}

	[Fact]
	public async Task OpenWrite_WithoutOverwrite_KeepsTheFile() {
		await _store.SetText("file", "previous content");

		Assert.Null(await _store.OpenWrite("file", false));

		Assert.Equal("previous content", await _store.GetText("file"));
	}
}
