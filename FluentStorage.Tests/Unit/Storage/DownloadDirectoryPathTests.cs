namespace FluentStorage.Tests.Unit.Storage;

public sealed class DownloadDirectoryPathTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
	private readonly IStore _store = StorageFactory.InMemory();

	public void Dispose() {
		if (Directory.Exists(_root))
			Directory.Delete(_root, true);
	}

	[Theory]
	[InlineData("folder/../../evil.txt")]
	[InlineData("folder/../target2/evil.txt")]
	[InlineData("folder/..\\..\\evil.txt")]
	public async Task DownloadDirectory_NameOutsideOfTheFolder_IsReportedAndNotWritten(string name) {
		await _store.SetText(name, "evil");
		await _store.SetText("folder/ok.txt", "ok");

		var results = await _store.DownloadDirectory("folder", Path.Combine(_root, "a", "target"));

		Assert.NotNull(Assert.Single(results, r => r.RemotePath.EndsWith("evil.txt")).Error);
		Assert.Equal(new[] { Path.Combine(_root, "a", "target", "ok.txt") }, Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
	}

	[Theory]
	[InlineData("folder/..name/a..b.txt")]
	[InlineData("folder/a/../b.txt")]
	public async Task DownloadDirectory_NameInsideOfTheFolder_IsWritten(string name) {
		await _store.SetText(name, "text");

		var results = await _store.DownloadDirectory("folder", Path.Combine(_root, "target"));

		Assert.Null(Assert.Single(results).Error);
		Assert.Single(Directory.GetFiles(Path.Combine(_root, "target"), "*", SearchOption.AllDirectories));
	}
}
