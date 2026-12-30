namespace FluentStorage.Tests.Unit.Queue;

public class MemoryMessagingTest {
	private const string Channel = "channel";
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

	private readonly IQueue _sut = QueueFactory.InMemory(Guid.NewGuid().ToString());

	[Fact]
	public async Task PeekMessages_ReturnsEachMessageOnce() {
		await _sut.SendMessages(Channel, new[] { QueueMessage.FromText("1"), QueueMessage.FromText("2") });

		List<QueueMessage> peeked = await Task.Run(() => _sut.PeekMessages(Channel, 10)).WaitAsync(Timeout);

		Assert.Equal(new[] { "1", "2" }, peeked.Select(m => m.StringContent));
	}

	[Fact]
	public async Task PeekMessages_LeavesTheQueueUnchanged() {
		await _sut.SendMessages(Channel, new[] { QueueMessage.FromText("1"), QueueMessage.FromText("2"), QueueMessage.FromText("3") });

		await Task.Run(() => _sut.PeekMessages(Channel, 1)).WaitAsync(Timeout);
		List<QueueMessage> received = await Task.Run(() => _sut.ReceiveMessages(Channel, 10)).WaitAsync(Timeout);

		Assert.Equal(new[] { "1", "2", "3" }, received.Select(m => m.StringContent));
		Assert.Equal(0, await _sut.GetMessageCount(Channel));
	}

	[Fact]
	public async Task ReceiveMessages_MessageVisibleLater_IsLeftInTheQueue() {
		var later = QueueMessage.FromText("later");
		later.NextVisibleTime = DateTimeOffset.UtcNow.AddHours(1);
		await _sut.SendMessages(Channel, new[] { later, QueueMessage.FromText("now") });

		List<QueueMessage> received = await Task.Run(() => _sut.ReceiveMessages(Channel, 10)).WaitAsync(Timeout);

		Assert.Equal("now", Assert.Single(received).StringContent);
		Assert.Equal(1, await _sut.GetMessageCount(Channel));
	}

	[Fact]
	public async Task ReceiveMessages_MessageVisibleSinceThePast_IsReceived() {
		var message = QueueMessage.FromText("test");
		message.NextVisibleTime = DateTimeOffset.UtcNow.AddHours(-1);
		await _sut.SendMessages(Channel, new[] { message });

		List<QueueMessage> received = await Task.Run(() => _sut.ReceiveMessages(Channel, 10)).WaitAsync(Timeout);

		Assert.Equal("test", Assert.Single(received).StringContent);
	}

	[Fact]
	public async Task ReceiveMessages_SkippingAMessage_KeepsTheOrder() {
		var later = QueueMessage.FromText("later");
		later.NextVisibleTime = DateTimeOffset.UtcNow.AddHours(1);
		await _sut.SendMessages(Channel, new[] { later, QueueMessage.FromText("1"), QueueMessage.FromText("2"), QueueMessage.FromText("3") });

		var received = new List<string>();
		for (int i = 0; i < 3; i++)
			received.AddRange((await Task.Run(() => _sut.ReceiveMessages(Channel, 1)).WaitAsync(Timeout)).Select(m => m.StringContent));

		Assert.Equal(new[] { "1", "2", "3" }, received);
	}

	[Fact]
	public async Task CreateChannel_ExistingChannel_KeepsItsMessages() {
		await _sut.CreateChannel(Channel);
		await _sut.SendMessage(Channel, QueueMessage.FromText("test"));

		await _sut.CreateChannel(Channel);

		Assert.Equal(1, await _sut.GetMessageCount(Channel));
	}
}
