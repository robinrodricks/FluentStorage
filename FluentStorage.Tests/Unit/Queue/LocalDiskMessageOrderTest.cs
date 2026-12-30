namespace FluentStorage.Tests.Unit.Queue;

public sealed class LocalDiskMessageOrderTest : IDisposable {
	private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

	public void Dispose() {
		if (Directory.Exists(_path))
			Directory.Delete(_path, true);
	}

	[Fact]
	public async Task SendMessages_ManyAtOnce_KeepsEveryMessageInOrder() {
		using IQueue queue = QueueFactory.Disk(_path);
		string[] sent = Enumerable.Range(0, 500).Select(i => i.ToString()).ToArray();

		await queue.SendMessages("channel", sent.Select(QueueMessage.FromText));

		List<QueueMessage> received = await queue.ReceiveMessages("channel", 1000);
		Assert.Equal(sent, received.Select(m => m.StringContent));
	}
}
