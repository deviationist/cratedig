namespace slskd.Tests.Unit.Transfers.Downloads;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using slskd.Transfers;
using slskd.Transfers.Downloads;
using Soulseek;
using Xunit;

/// <summary>
///     A preview still fetching a file holds the client's one transfer of it; a download of that file asks it to give
///     way before anything else, so it is not refused as already in progress.
/// </summary>
public class YieldTests
{
    [Fact]
    public async Task An_Enqueue_Asks_Previews_To_Give_Way_Before_Contacting_The_User()
    {
        var order = new List<string>();
        var previews = new Mock<IYieldsToDownloads>();
        previews.Setup(p => p.YieldAsync(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("yield"))
            .Returns(Task.CompletedTask);

        var client = new Mock<ISoulseekClient>();
        client.Setup(c => c.GetUserEndPointAsync(It.IsAny<string>(), It.IsAny<CancellationToken?>()))
            .Callback(() => order.Add("endpoint"))
            .ThrowsAsync(new UserOfflineException("offline"));

        var service = Service(client.Object, previews.Object);

        await Assert.ThrowsAsync<UserOfflineException>(() => service.EnqueueAsync("alice", new[] { ("@@a\\01.flac", 100L), ("@@a\\02.flac", 200L) }));

        Assert.Equal(new[] { "yield", "endpoint" }, order);
        previews.Verify(p => p.YieldAsync("alice", It.Is<IEnumerable<string>>(f => f.SequenceEqual(new[] { "@@a\\01.flac", "@@a\\02.flac" })), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Without_Previews_An_Enqueue_Goes_Ahead_As_Before()
    {
        var client = new Mock<ISoulseekClient>();
        client.Setup(c => c.GetUserEndPointAsync(It.IsAny<string>(), It.IsAny<CancellationToken?>()))
            .ThrowsAsync(new UserOfflineException("offline"));

        var service = Service(client.Object, previews: null);

        await Assert.ThrowsAsync<UserOfflineException>(() => service.EnqueueAsync("alice", new[] { ("@@a\\01.flac", 100L) }));
    }

    private static DownloadService Service(ISoulseekClient client, IYieldsToDownloads previews)
        => new(
            new Mock<IBatchService>().Object,
            new Mock<slskd.Search.ISearchService>().Object,
            new TestOptionsMonitor<Options>(new Options()),
            client,
            new Mock<IDbContextFactory<TransfersDbContext>>().Object,
            null,
            null,
            null,
            null,
            previews);
}
