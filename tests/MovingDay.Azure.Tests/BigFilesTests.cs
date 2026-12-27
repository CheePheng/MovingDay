using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace MovingDay.Azure.Tests;

/// <summary>What goes over the line when a file is stored. The storage here takes everything and remembers how much came at once.</summary>
public class BigFilesTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_big_file_goes_up_in_parts()
    {
        using var storage = new TcpListener(IPAddress.Loopback, 0);
        storage.Start();
        var sizes = new ConcurrentQueue<int>();
        _ = Task.Run(() => TakeAsync(storage, sizes), Stop);
        var home = new AzureHome(new AzureAddress("Server=nowhere", $"DefaultEndpointsProtocol=http;AccountName=x;AccountKey=AAAA;BlobEndpoint=http://{storage.LocalEndpoint}/x", "files"));

        await home.StoreAsync("photo", new byte[9 << 20], Stop);

        // The last call only says in which order the parts belong together.
        Assert.Equal([4 << 20, 4 << 20, 1 << 20], sizes.Take(3));
        Assert.Equal(4, sizes.Count);
    }

    static async Task TakeAsync(TcpListener storage, ConcurrentQueue<int> sizes)
    {
        while (true)
        {
            using var caller = await storage.AcceptTcpClientAsync(Stop);
            var line = caller.GetStream();
            var head = "";
            while (!head.EndsWith("\r\n\r\n", StringComparison.Ordinal)) head += (char)line.ReadByte();
            var size = int.Parse(head.Split("\r\n").Single(it => it.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase)).Split(' ')[1], CultureInfo.InvariantCulture);
            await line.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), Stop);
            await line.ReadExactlyAsync(new byte[size], Stop);
            sizes.Enqueue(size);
            await line.WriteAsync("HTTP/1.1 201 Created\r\nContent-Length: 0\r\nConnection: close\r\nETag: \"1\"\r\nLast-Modified: Sun, 27 Dec 2026 12:00:00 GMT\r\n\r\n"u8.ToArray(), Stop);
        }
    }
}
