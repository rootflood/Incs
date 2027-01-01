using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Monsajem_Incs.Collection.Array.Base;
using Monsajem_Incs.Database.Base;
using Monsajem_Incs.Database.CDN;
using Monsajem_Incs.Database.Register;
using Monsajem_Incs.Net.Base.Service;
using Monsajem_Incs.Net.Tcp.Socket;
using Monsajem_Incs.Serialization;
using Monsajem_Incs.Serialization.Runtime;
using Monsajem_Incs.Database.Stream;

public sealed class SerializerEnvelope
{
    public int Id;
    public string Name;
    public decimal Amount;
    public DateTime CreatedAt;
    public Guid Token;
    public List<int> Values;
    public byte[] Raw;
    public SerializerChild Child;
}

public sealed class SerializerChild
{
    public string Description;
    public Guid Token;
}

public sealed class DatabaseRow
{
    public int Id;
    public string Name;
    public decimal Amount;
}

public sealed class NetworkRow
{
    public int Id;
    public string Name;
}

internal static class Program
{
    private static async Task<int> Main()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "Monsajem_Incs_DatabaseNetwork_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var tests = new List<(string Name, Func<Task> Run)>
        {
            ("Legacy and runtime Serializer round-trip", () => RunSync(TestSerializer)),
            ("MemoryRegister and FileRegister serialization", () => RunSync(() => TestRegisters(root))),
            ("ArrayTable in-memory provider serialization", () => RunSync(TestArrayTable)),
            ("StreamTable record serialization", () => RunSync(TestStreamTable)),
            ("CDNTable register serialization", () => RunSync(() => TestCdnTable(root))),
            ("Network Enumerable Count and Reset", () => RunSync(TestNetworkEnumerable)),
            ("Network socket packet ordering and send failure propagation", TestNetworkSocket),
            ("TCP NetworkService serialization and database synchronization", TestTcpNetwork)
        };

        if (OperatingSystem.IsWindows())
        {
            tests.Add(("DirectoryTable file database serialization", () => RunSync(() => TestDirectoryTable(root))));
            tests.Add(("KeyValue.DirBased database serialization", () => RunSync(() => TestKeyValueDatabase(root))));
        }
        else
        {
            Console.WriteLine("[SKIP] DirectoryTable and KeyValue.DirBased runtime tests: these providers currently build paths with Windows backslashes.");
        }

        var failed = 0;
        Console.WriteLine("Serializer / Database / Network integration tests");
        Console.WriteLine(new string('=', 76));

        foreach (var test in tests)
        {
            Console.WriteLine("[RUN ] " + test.Name);
            try
            {
                await test.Run().WaitAsync(TimeSpan.FromSeconds(45)).ConfigureAwait(false);
                Console.WriteLine("[PASS] " + test.Name);
            }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine("[FAIL] " + test.Name);
                Console.WriteLine(error);

                // Do not continue with shared provider state after a test
                // timeout; the timed-out worker may still be unwinding.
                if (error is TimeoutException)
                    break;
            }
        }

        Console.WriteLine(new string('-', 76));
        Console.WriteLine("Passed: " + (tests.Count - failed) + "   Failed: " + failed + "   Total: " + tests.Count);
        return failed == 0 ? 0 : 1;
    }

    private static Task RunSync(Action action)
    {
        // Run synchronous provider tests on a worker so the per-test
        // WaitAsync timeout in Main can also protect synchronous code.
        return Task.Run(action);
    }

    private static SerializerEnvelope CreateEnvelope()
    {
        return new SerializerEnvelope
        {
            Id = 42,
            Name = "مقدار آزمایشی",
            Amount = 1234.567m,
            CreatedAt = new DateTime(2026, 12, 29, 12, 30, 0, DateTimeKind.Utc),
            Token = Guid.Parse("16a8205b-1ce4-4a81-92cc-7b11ad321f11"),
            Values = new List<int> { 2, 3, 5, 7, 11 },
            Raw = new byte[] { 0, 1, 127, 128, 254, 255 },
            Child = new SerializerChild
            {
                Description = "nested serializer value",
                Token = Guid.Parse("d57a6177-b3cc-4fb9-8e40-c7cc6d5f32f0")
            }
        };
    }

    private static void TestSerializer()
    {
        var original = CreateEnvelope();

        var legacyBytes = original.Serialize();
        var legacyCopy = legacyBytes.Deserialize<SerializerEnvelope>();
        AssertEnvelope(original, legacyCopy, "Legacy Serializer");

        var runtimeBytes = RuntimeSerializer.Serialize(original);
        var runtimeCopy = RuntimeSerializer.Deserialize<SerializerEnvelope>(runtimeBytes);
        AssertEnvelope(original, runtimeCopy, "RuntimeSerializer");
    }

    private static void AssertEnvelope(
        SerializerEnvelope expected,
        SerializerEnvelope actual,
        string serializerName)
    {
        Assert(actual != null, serializerName + " returned null.");
        Assert(actual.Id == expected.Id, serializerName + " did not restore Id.");
        Assert(actual.Name == expected.Name, serializerName + " did not restore UTF-8 text.");
        Assert(actual.Amount == expected.Amount, serializerName + " did not restore decimal.");
        Assert(actual.CreatedAt == expected.CreatedAt, serializerName + " did not restore DateTime.");
        Assert(actual.Token == expected.Token, serializerName + " did not restore Guid.");
        Assert(actual.Values != null && actual.Values.Count == expected.Values.Count,
            serializerName + " did not restore the generic list.");
        Assert(actual.Values.SequenceEqual(expected.Values),
            serializerName + " restored different list values.");
        Assert(actual.Raw != null && actual.Raw.SequenceEqual(expected.Raw),
            serializerName + " did not restore byte array values.");
        Assert(actual.Child != null &&
               actual.Child.Description == expected.Child.Description &&
               actual.Child.Token == expected.Child.Token,
            serializerName + " did not restore the nested object.");
    }

    private static void TestRegisters(string root)
    {
        var expected = CreateEnvelope();

        var memory = new MemoryRegister<SerializerEnvelope>();
        memory.Save(expected);
        Assert(memory.Value != null && memory.Value.Token == expected.Token,
            "MemoryRegister did not retain the saved value.");

        var registerPath = Path.Combine(root, "serializer-register.bin");
        var writer = new FileRegister<SerializerEnvelope>(registerPath);
        writer.Save(expected);

        var reader = new FileRegister<SerializerEnvelope>(registerPath);
        reader.Load();
        AssertEnvelope(expected, reader.Value, "FileRegister");
    }

    private static void TestArrayTable()
    {
        var table = new Monsajem_Incs.Database.ArrayTable<DatabaseRow, int>(
            row => row.Id,
            IsUpdateAble: true);

        table.Insert(row =>
        {
            row.Id = 5;
            row.Name = "array-record";
            row.Amount = 5.25m;
        });

        var inserted = table.GetItem(table.GetPosition(5)).Value;
        Assert(inserted.Name == "array-record" && inserted.Amount == 5.25m,
            "ArrayTable did not restore its serialized record.");

        table.Update(table.GetPosition(5), row => row.Name = "updated-array-record");
        Assert(table.GetItem(table.GetPosition(5)).Value.Name == "updated-array-record",
            "ArrayTable did not restore the updated record.");

        table.Delete(table.GetPosition(5));
        Assert(!table.IsExist(5), "ArrayTable did not delete the requested record.");
    }

    private static void TestStreamTable()
    {
        using var stream = new MemoryStream();
        var table = new StreamTable<DatabaseRow, int>(
            "ci-stream-table",
            stream,
            row => row.Id,
            IsUpdateAble: true);

        table.Insert(row =>
        {
            row.Id = 7;
            row.Name = "stream-record";
            row.Amount = 17.25m;
        });

        var inserted = table.GetItem(table.GetPosition(7)).Value;
        Assert(inserted.Name == "stream-record" && inserted.Amount == 17.25m,
            "StreamTable did not restore the inserted serialized record.");
        Assert(stream.Length > 0, "StreamTable did not write serialized bytes to its backing stream.");

        table.Update(table.GetPosition(7), row => row.Name = "updated-stream-record");
        Assert(table.GetItem(table.GetPosition(7)).Value.Name == "updated-stream-record",
            "StreamTable did not restore the updated record.");
    }

    private static void TestDirectoryTable(string root)
    {
        var directory = Path.Combine(root, "directory-table");
        Directory.CreateDirectory(directory);

        var table = new Monsajem_Incs.Database.DirectoryTable.DirectoryTable<DatabaseRow, int>(
            directory,
            row => row.Id,
            IsUpdateAble: true);

        table.Insert(row =>
        {
            row.Id = 11;
            row.Name = "directory-record";
            row.Amount = 11.5m;
        });

        Assert(table.GetItem(table.GetPosition(11)).Value.Name == "directory-record",
            "DirectoryTable did not restore its serialized record.");

        table.Update(table.GetPosition(11), row => row.Name = "updated-directory-record");
        Assert(table.GetItem(table.GetPosition(11)).Value.Name == "updated-directory-record",
            "DirectoryTable did not restore the updated record.");

        // Delete(ValueType) is unambiguous when KeyType is int because
        // Delete(int) also represents a position-based overload.
        table.Delete(new DatabaseRow { Id = 11 });
        Assert(!table.IsExist(11), "DirectoryTable did not delete the requested record.");
    }

    private static void TestKeyValueDatabase(string root)
    {
        var directory = Path.Combine(root, "key-value-table");

        using (var table = new Monsajem_Incs.Database.KeyValue.DirBased.Table<DatabaseRow, int>(
                   directory,
                   row => row.Id,
                   IsUpdatAble: true))
        {
            table.Insert(row =>
            {
                row.Id = 23;
                row.Name = "key-value-record";
                row.Amount = 23.75m;
            });

            Assert(table.GetItem(table.GetPosition(23)).Value.Name == "key-value-record",
                "KeyValue.DirBased.Table did not restore its serialized record.");

            table.Update(table.GetPosition(23), row => row.Name = "updated-key-value-record");
        }

        // TableFinder keeps an in-process registry; remove the closed test table
        // before recreating the same persisted table name in this process.
        Assert(TableFinder.RemoveTable("key-value-table"),
            "TableFinder did not release the closed key-value table registration.");

        using var reopened = new Monsajem_Incs.Database.KeyValue.DirBased.Table<DatabaseRow, int>(
            directory,
            row => row.Id,
            IsUpdatAble: true);

        var restored = reopened.GetItem(reopened.GetPosition(23)).Value;
        Assert(restored.Name == "updated-key-value-record" && restored.Amount == 23.75m,
            "KeyValue.DirBased.Table did not reload its key index and serialized record.");
    }

    private static void TestCdnTable(string root)
    {
        var oldAutoSave = DataRegister.AutoSave;
        try
        {
            DataRegister.AutoSave = false;
            var registerPath = Path.Combine(root, "cdn-register.bin");
            DataRegister.Register = new FileRegister<object>(registerPath);

            var table = new CDNTable<DatabaseRow, int>(
                "ci-serializer-cdn-table",
                row => row.Id);

            table.Insert(row =>
            {
                row.Id = 31;
                row.Name = "cdn-record";
                row.Amount = 31.25m;
            });

            Assert(table.GetItem(table.GetPosition(31)).Value.Name == "cdn-record",
                "CDNTable did not restore its in-memory serialized record.");

            DataRegister.Register.Save();
            Assert(File.Exists(registerPath) && new FileInfo(registerPath).Length > 0,
                "CDNTable did not persist its register through FileRegister.");
        }
        finally
        {
            DataRegister.AutoSave = oldAutoSave;
        }
    }

    private static Table<NetworkRow, int> CreateNetworkTable()
    {
        var storage = new List<(NetworkRow Value, ulong UpdateCode)>();
        var items = new DynamicArray<(NetworkRow Value, ulong UpdateCode)>();

        items._GetItem = position => storage[position];
        items._SetItem = (position, value) => storage[position] = value;
        items._DeleteByPosition = position =>
        {
            storage.RemoveAt(position);
            items.Length--;
        };
        items._insert = (value, position) =>
        {
            storage.Insert(position, value);
            items.Length++;
        };

        return new Table<NetworkRow, int>(
            items,
            new MemoryRegister<ulong>(),
            row => row.Id,
            IsUpdateAble: true);
    }

    private static async Task TestTcpNetwork()
    {
        var listener = new TcpServerSocket();
        TcpClientSocket clientSocket = null;
        Monsajem_Incs.Net.Base.Socket.ClientSocket<EndPoint> acceptedSocket = null;

        try
        {
            Console.WriteLine("[TCP 01] Starting listener.");
            listener.BeginService(new IPEndPoint(IPAddress.Loopback, 0));
            var endpoint = listener.ServerSocket.LocalEndPoint;

            var acceptTask = Task.Run(() => listener.WaitForAccept());
            clientSocket = new TcpClientSocket();
            Console.WriteLine("[TCP 02] Connecting client.");
            await clientSocket.Connect(endpoint).ConfigureAwait(false);
            acceptedSocket = await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Console.WriteLine("[TCP 03] Client accepted.");

            var client = new AsyncOprations<EndPoint>(clientSocket, IsServer: false);
            var server = new AsyncOprations<EndPoint>(acceptedSocket, IsServer: true);

            var sent = CreateEnvelope();
            var receiving = server.GetData<SerializerEnvelope>();
            Console.WriteLine("[TCP 04] Sending first serializer envelope.");
            await client.SendData(sent).ConfigureAwait(false);
            Console.WriteLine("[TCP 05] First serializer envelope sent; awaiting receive.");
            var received = await receiving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            AssertEnvelope(sent, received, "TCP NetworkService");
            Console.WriteLine("[TCP 06] First serializer envelope received.");

            var response = CreateEnvelope();
            response.Id = 99;
            response.Name = "server-response";
            var receivingResponse = client.GetData<SerializerEnvelope>();
            Console.WriteLine("[TCP 07] Sending serializer response.");
            await server.SendData(response).ConfigureAwait(false);
            var receivedResponse = await receivingResponse.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            AssertEnvelope(response, receivedResponse, "TCP NetworkService response");
            Console.WriteLine("[TCP 08] Serializer response received.");

            // Exercise the DatabaseInterface Network extensions over the same
            // real TCP channel. This path serializes update metadata and rows.
            var source = CreateNetworkTable();
            var target = CreateNetworkTable();
            source.Insert(new NetworkRow { Id = 1, Name = "initial-network-row" });

            Console.WriteLine("[TCP 09] Starting initial database snapshot synchronization.");
            var sendSnapshot = client.SendUpdate(source);
            var receiveSnapshot = server.GetUpdate(target);
            await Task.WhenAll(
                TraceTaskCompletion("initial SendUpdate", sendSnapshot),
                TraceTaskCompletion("initial GetUpdate", receiveSnapshot));
            Console.WriteLine("[TCP 10] Initial database snapshot synchronization completed.");

            Assert(receiveSnapshot.Result, "TCP GetUpdate did not report the initial table changes.");
            Assert(target.GetItem(target.GetPosition(1)).Value.Name == "initial-network-row",
                "TCP database synchronization did not restore the initial row.");

            source.Update(source.GetPosition(1), row => row.Name = "updated-network-row");
            Console.WriteLine("[TCP 11] Starting incremental database synchronization.");
            var sendUpdate = client.SendUpdate(source);
            var receiveUpdate = server.GetUpdate(target);
            await Task.WhenAll(
                TraceTaskCompletion("incremental SendUpdate", sendUpdate),
                TraceTaskCompletion("incremental GetUpdate", receiveUpdate));
            Console.WriteLine("[TCP 12] Incremental database synchronization completed.");

            Assert(receiveUpdate.Result, "TCP GetUpdate did not report the row update.");
            Assert(target.GetItem(target.GetPosition(1)).Value.Name == "updated-network-row",
                "TCP database synchronization did not restore the updated row.");
        }
        finally
        {
            if (clientSocket != null)
            {
                try { await clientSocket.Close().ConfigureAwait(false); }
                catch { }
            }

            if (acceptedSocket != null)
            {
                try { await acceptedSocket.Close().ConfigureAwait(false); }
                catch { }
            }

            try { listener.ServerSocket.Close(); }
            catch { }
        }
    }


    private static void TestNetworkEnumerable()
    {
        var enumerable = new Monsajem_Incs.Net.Base.Enumerable<int>();
        var current = 0;
        enumerable.Current = () => current++;
        enumerable.Count = 3;

        var iterator = ((IEnumerable<int>)enumerable).GetEnumerator();
        var itemCount = 0;
        while (iterator.MoveNext())
        {
            _ = iterator.Current;
            itemCount++;
        }
        Assert(itemCount == 3, "Network Enumerable.Count did not stop after the requested number of items.");

        // Reset must restore both the underlying count and the first MoveNext
        // behavior; otherwise the first item is skipped on a second pass.
        iterator.Reset();
        itemCount = 0;
        while (iterator.MoveNext())
        {
            _ = iterator.Current;
            itemCount++;
        }
        Assert(itemCount == 3, "Network Enumerable.Reset did not restart the enumeration.");
        iterator.Dispose();
    }

    private static async Task TestNetworkSocket()
    {
        var socket = new RecordingClientSocket();
        await socket.Connect(1).ConfigureAwait(false);
        try
        {
            var firstPayload = new byte[] { 11, 12, 13 };
            var secondPayload = new byte[] { 21, 22 };

            await Task.WhenAll(
                socket.SendPacket(firstPayload),
                socket.SendPacket(secondPayload)).ConfigureAwait(false);

            var writes = socket.GetWrites();
            Assert(writes.Length == 4, "Concurrent packet sends did not produce two complete packet frames.");

            var firstPacketIsWhole =
                writes[0].SequenceEqual(BitConverter.GetBytes(firstPayload.Length)) &&
                writes[1].SequenceEqual(firstPayload) &&
                writes[2].SequenceEqual(BitConverter.GetBytes(secondPayload.Length)) &&
                writes[3].SequenceEqual(secondPayload);
            var secondPacketIsWhole =
                writes[0].SequenceEqual(BitConverter.GetBytes(secondPayload.Length)) &&
                writes[1].SequenceEqual(secondPayload) &&
                writes[2].SequenceEqual(BitConverter.GetBytes(firstPayload.Length)) &&
                writes[3].SequenceEqual(firstPayload);

            Assert(firstPacketIsWhole || secondPacketIsWhole,
                "Concurrent SendPacket calls interleaved packet headers and payloads.");
        }
        finally
        {
            await socket.Close().ConfigureAwait(false);
        }

        var failingSocket = new FailingClientSocket();
        await failingSocket.Connect(1).ConfigureAwait(false);
        var failureWasPropagated = false;
        try
        {
            await failingSocket.Send(new byte[] { 1 }).ConfigureAwait(false);
        }
        catch (IOException)
        {
            failureWasPropagated = true;
        }
        finally
        {
            await failingSocket.Close().ConfigureAwait(false);
        }

        Assert(failureWasPropagated,
            "ClientSocket.Send swallowed an exception raised by the underlying transport.");
    }

    private sealed class RecordingClientSocket :
        Monsajem_Incs.Net.Base.Socket.ClientSocket<int>
    {
        private readonly object Sync = new();
        private readonly List<byte[]> Writes = new();

        protected override Task Inner_Connect(int Address) => Task.CompletedTask;

        protected override Task Inner_Disconnect() => Task.CompletedTask;

        protected override async Task Inner_Send(byte[] Data)
        {
            // Encourage concurrent callers to overlap at the transport layer.
            await Task.Delay(10).ConfigureAwait(false);
            lock (Sync)
                Writes.Add((byte[])Data.Clone());
        }

        public byte[][] GetWrites()
        {
            lock (Sync)
                return Writes.Select(Data => (byte[])Data.Clone()).ToArray();
        }
    }

    private sealed class FailingClientSocket :
        Monsajem_Incs.Net.Base.Socket.ClientSocket<int>
    {
        protected override Task Inner_Connect(int Address) => Task.CompletedTask;

        protected override Task Inner_Disconnect() => Task.CompletedTask;

        protected override Task Inner_Send(byte[] Data) =>
            Task.FromException(new IOException("Simulated transport send failure."));
    }

    private static async Task TraceTaskCompletion(string name, Task task)
    {
        Console.WriteLine("[TCP WAIT] " + name + " started.");
        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            Console.WriteLine("[TCP WAIT] " + name + " completed.");
        }
        catch (Exception error)
        {
            Console.WriteLine("[TCP WAIT] " + name + " failed: " + error);
            throw;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
