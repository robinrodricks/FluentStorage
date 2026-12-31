namespace FluentStorage.Tests.Unit.Storage;

public sealed class DiskStoreMoveObjectTests : IDisposable {
	private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
	private readonly IStore _store;

	public DiskStoreMoveObjectTests() {
		_store = StorageFactory.Disk(_path);
	}

	public void Dispose() {
		if (Directory.Exists(_path))
			Directory.Delete(_path, true);
	}

	[Theory]
	[InlineData("folder/file")]
	[InlineData("/folder//file")]
	[InlineData("folder/./file")]
	[InlineData("folder/../folder/file")]
	public async Task MoveObject_OntoItself_KeepsTheFile(string newPath) {
		await SetObject("folder/file", "content", "a");

		Assert.True(await _store.MoveObject("folder/file", newPath, true));

		Assert.Equal("content", await _store.GetText("folder/file"));
		Assert.Equal("a", (await _store.GetObjectInfo("folder/file")).Metadata["key"]);
	}

	[Fact]
	public async Task MoveObject_BothHaveMetadata_ReplacesFileAndMetadata() {
		await SetObject("old", "old content", "old");
		await SetObject("new", "new content", "new");

		Assert.True(await _store.MoveObject("old", "new", true));

		Assert.Equal("old content", await _store.GetText("new"));
		Assert.Equal("old", (await _store.GetObjectInfo("new")).Metadata["key"]);
		Assert.False(File.Exists(Path.Combine(_path, "old.attr")));
	}

	[Fact]
	public async Task MoveObject_OnlyDestinationHasMetadata_DropsItsMetadata() {
		await _store.SetText("old", "old content");
		await SetObject("new", "new content", "new");

		Assert.True(await _store.MoveObject("old", "new", true));

		Assert.Empty((await _store.GetObjectInfo("new")).Metadata);
	}

	private async Task SetObject(string path, string content, string value) {
		await _store.SetText(path, content);
		var info = await _store.GetObjectInfo(path);
		info.Metadata["key"] = value;
		await _store.SetObjectInfo(info);
	}
}
