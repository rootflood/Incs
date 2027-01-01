using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Monsajem_Incs.Database;
using Monsajem_Incs.Database.Base;
using Monsajem_Incs.Database.CDN;
using Monsajem_Incs.Database.DirectoryTable;
using Monsajem_Incs.Database.Register;
using Monsajem_Incs.Database.Stream;
using LiteDB;

internal static class Program
{
    private const string InitialPayload = "Incs database benchmark payload 000000000000000000000000";
    private const string UpdatedPayload = "Incs database benchmark payload 111111111111111111111111";
    private const string InsertedPayload = "Incs database benchmark payload 222222222222222222222222";
    private const int ActionsPerOperation = 20;
    private const int WarmupRecordCount = 100;
    private static readonly TimeSpan PreparationTimeout = TimeSpan.FromMinutes(5);

    private static int Main(string[] args)
    {
        string provider;
        string countText;
        string output;

        try
        {
            provider = GetOption(args, "--provider");
            countText = GetOption(args, "--count");
            output = GetOption(args, "--output");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }

        if (!int.TryParse(countText, out var count) || count < ActionsPerOperation * 5)
        {
            Console.Error.WriteLine($"--count must be at least {ActionsPerOperation * 5} so the 20-position samples stay distinct.");
            return 2;
        }

        var result = new BenchmarkResult
        {
            Provider = provider,
            RecordCount = count,
            ExpectedActionsPerOperation = ActionsPerOperation,
            StartedUtc = DateTimeOffset.UtcNow,
            OperatingSystem = RuntimeInformation.OSDescription,
            Runtime = RuntimeInformation.FrameworkDescription,
            ProcessorCount = Environment.ProcessorCount,
            CpuName = Environment.GetEnvironmentVariable("DB_BENCH_CPU")
                      ?? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")
                      ?? "Not captured",
            RamGb = Environment.GetEnvironmentVariable("DB_BENCH_RAM_GB") ?? "Not captured",
            Machine = Environment.MachineName,
            Commit = Environment.GetEnvironmentVariable("GITHUB_SHA") ?? "local"
        };

        SaveResult(output, result);

        try
        {
            RunBenchmark(result, output);
            result.Status = "Passed";
        }
        catch (PreparationTimeoutException exception)
        {
            // A preparation timeout is an intentional skip, not a suite failure.
            // The workflow records it and proceeds to the next provider/count pair.
            result.Status = "PreparationTimedOut";
            result.PreparationMilliseconds = exception.Elapsed.TotalMilliseconds;
            result.PreparedRecordCount = exception.InsertedRecordCount;
            result.FinalRecordCount = exception.InsertedRecordCount;
            result.Error = exception.Message;
            Console.Error.WriteLine(exception.Message);
        }
        catch (Exception exception)
        {
            result.Status = "Failed";
            result.Error = exception.ToString();
            Console.Error.WriteLine(exception);
        }
        finally
        {
            result.CompletedUtc = DateTimeOffset.UtcNow;
            SaveResult(output, result);
        }

        Console.WriteLine(
            $"{result.Provider} / {result.RecordCount:N0} records | {result.Status} | " +
            $"{result.Operations.Count} operation stages | " +
            $"prepared={result.PreparedRecordCount:N0} | final={result.FinalRecordCount:N0}");

        if (result.Status == "PreparationTimedOut")
        {
            Console.WriteLine(
                $"  Initial preparation timed out after {result.PreparationMilliseconds / 1000d:N1} seconds; " +
                $"inserted {result.PreparedRecordCount:N0}/{result.RecordCount:N0} records. " +
                "This run was skipped.");
        }

        foreach (var operation in result.Operations)
        {
            Console.WriteLine(
                $"  {operation.Name}: {operation.Status}, " +
                $"{operation.Samples.Count}/{ActionsPerOperation} actions, " +
                $"best={operation.BestActionTimeMilliseconds:N6} ms, " +
                $"worst={operation.WorstActionTimeMilliseconds:N6} ms");
        }

        return result.Status is "Passed" or "PreparationTimedOut" ? 0 : 1;
    }

    private static string GetOption(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
            throw new ArgumentException($"Missing required option: {name}");
        return args[index + 1];
    }

    private static void RunBenchmark(BenchmarkResult result, string output)
    {
        ValidateProvider(result.Provider);

        var root = Path.Combine(
            Path.GetTempPath(),
            "Monsajem-Incs-DatabaseBenchmarks",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            // Warm-up uses a separate temporary table and is never part of the measured dataset.
            WarmUp(result.Provider, Path.Combine(root, "warmup"));

            using var table = CreateTable(result.Provider, Path.Combine(root, "measured"));

            // Phase 1: prepare the complete dataset exactly once. No timing data is taken here.
            var preparation = Stopwatch.StartNew();
            InsertInitialRecords(table, result.RecordCount, preparation);
            preparation.Stop();

            result.PreparationMilliseconds = preparation.Elapsed.TotalMilliseconds;
            result.PreparedRecordCount = table.Count;
            if (result.PreparedRecordCount != result.RecordCount)
                throw new InvalidOperationException(
                    $"Preparation mismatch: expected {result.RecordCount:N0}, " +
                    $"found {result.PreparedRecordCount:N0} records.");

            SaveResult(output, result);

            // Each operation selects one distinct point from each of 20 equal-width regions.
            // Even keys are seeded; odd keys are available for interleaved inserts.
            var findPositions = GetDistributedPositions(result.RecordCount, 1, 5);
            var updatePositions = GetDistributedPositions(result.RecordCount, 2, 5);
            var insertPositions = GetDistributedPositions(result.RecordCount, 3, 5);
            var deletePositions = GetDistributedPositions(result.RecordCount, 4, 5);

            // Phase 2: fixed operation order. No stage refills or recreates the measured table.
            RunOperation(result, output, "FindItem_1",
                operation => RunFindItem(table, findPositions, operation));

            RunOperation(result, output, "Update_2",
                operation => RunUpdate(table, updatePositions, operation));

            RunOperation(result, output, "Insert_3",
                operation => RunInsert(table, insertPositions, operation));

            RunOperation(result, output, "Delete_4",
                operation => RunDelete(table, deletePositions, operation));

            result.FinalRecordCount = table.Count;
            if (result.FinalRecordCount != result.RecordCount)
                throw new InvalidOperationException(
                    $"Final row-count mismatch: expected {result.RecordCount:N0}, " +
                    $"found {result.FinalRecordCount:N0}. Insert and delete stages must balance.");

            // Confirm updated records remain changed and inserted records still exist.
            foreach (var position in updatePositions)
            {
                var id = position * 2;
                var item = table.Find(id);
                if (item is null || item.Id != id || item.Payload != UpdatedPayload)
                    throw new InvalidOperationException($"Update final verification failed for record {id}.");
            }

            foreach (var position in insertPositions)
            {
                var id = position * 2 + 1;
                var item = table.Find(id);
                if (item is null || item.Id != id || item.Payload != InsertedPayload)
                    throw new InvalidOperationException($"Insert final verification failed for record {id}.");
            }
        }
        finally
        {
            // The KeyValue.DirBased table stops and joins its saver during Dispose.
            TryDeleteDirectory(root);
        }
    }

    private static void RunOperation(
        BenchmarkResult result,
        string output,
        string name,
        Action<OperationResult> execute)
    {
        var operation = new OperationResult
        {
            Name = name,
            Status = "Running",
            RecordCount = result.RecordCount,
            ExpectedActions = ActionsPerOperation,
            StartedUtc = DateTimeOffset.UtcNow
        };

        result.Operations.Add(operation);
        SaveResult(output, result);

        try
        {
            execute(operation);
            if (operation.Samples.Count != ActionsPerOperation)
                throw new InvalidOperationException(
                    $"{name} completed {operation.Samples.Count} actions; expected {ActionsPerOperation}.");

            UpdateOperationSummary(operation);
            operation.Status = "Passed";
        }
        catch (Exception exception)
        {
            operation.Status = "Failed";
            operation.Error = exception.ToString();
            throw;
        }
        finally
        {
            operation.CompletedUtc = DateTimeOffset.UtcNow;
            UpdateOperationSummary(operation);
            SaveResult(output, result);
        }
    }

    private static void RunFindItem(
        IBenchmarkStore table,
        int[] positions,
        OperationResult operation)
    {
        for (var index = 0; index < positions.Length; index++)
        {
            var key = positions[index] * 2;
            BenchmarkRecord found = null;
            var sample = MeasureAction(index + 1, key, () => found = table.Find(key));
            if (found is null || found.Id != key || found.Payload != InitialPayload)
                throw new InvalidOperationException($"FindItem verification failed for key {key}.");
            operation.Samples.Add(sample);
        }
    }

    private static void RunUpdate(
        IBenchmarkStore table,
        int[] positions,
        OperationResult operation)
    {
        for (var index = 0; index < positions.Length; index++)
        {
            var key = positions[index] * 2;
            var oldValue = new BenchmarkRecord { Id = key, Payload = InitialPayload };
            var sample = MeasureAction(index + 1, key,
                () => table.Update(oldValue, value => value.Payload = UpdatedPayload));
            var updated = table.Find(key);
            if (updated is null || updated.Id != key || updated.Payload != UpdatedPayload)
                throw new InvalidOperationException($"Update verification failed for key {key}.");
            operation.Samples.Add(sample);
        }
    }

    private static void RunInsert(
        IBenchmarkStore table,
        int[] positions,
        OperationResult operation)
    {
        for (var index = 0; index < ActionsPerOperation; index++)
        {
            var key = positions[index] * 2 + 1;
            var sample = MeasureAction(index + 1, key, () => table.Insert(key, InsertedPayload));
            var inserted = table.Find(key);
            if (inserted is null || inserted.Id != key || inserted.Payload != InsertedPayload)
                throw new InvalidOperationException($"Insert verification failed for key {key}.");
            operation.Samples.Add(sample);
        }
    }

    private static void RunDelete(
        IBenchmarkStore table,
        int[] positions,
        OperationResult operation)
    {
        var descending = positions.OrderByDescending(position => position).ToArray();
        for (var index = 0; index < descending.Length; index++)
        {
            var key = descending[index] * 2;
            var oldValue = new BenchmarkRecord { Id = key, Payload = InitialPayload };
            var sample = MeasureAction(index + 1, key, () => table.Delete(oldValue));
            if (table.Find(key) is not null)
                throw new InvalidOperationException($"Delete verification failed for key {key}.");
            operation.Samples.Add(sample);
        }
    }

    private static ActionSample MeasureAction(int actionIndex, int recordId, Action action)
    {
        // Timer and diagnostic counters are prepared before the measured interval.
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var gen0Before = GC.CollectionCount(0);
        var gen1Before = GC.CollectionCount(1);
        var gen2Before = GC.CollectionCount(2);

        var start = Stopwatch.GetTimestamp();
        action();
        var elapsedTicks = Stopwatch.GetTimestamp() - start;

        return new ActionSample
        {
            Index = actionIndex,
            RecordId = recordId,
            ElapsedTicks = elapsedTicks,
            ElapsedMilliseconds = elapsedTicks * 1000d / Stopwatch.Frequency,
            AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore,
            Gen0Collections = GC.CollectionCount(0) - gen0Before,
            Gen1Collections = GC.CollectionCount(1) - gen1Before,
            Gen2Collections = GC.CollectionCount(2) - gen2Before
        };
    }

    private static void UpdateOperationSummary(OperationResult operation)
    {
        var times = operation.Samples
            .Select(sample => sample.ElapsedMilliseconds)
            .Where(value => double.IsFinite(value) && value >= 0)
            .OrderBy(value => value)
            .ToArray();

        operation.CompletedActions = times.Length;
        if (times.Length == 0)
            return;

        operation.BestActionTimeMilliseconds = times[0];
        operation.WorstActionTimeMilliseconds = times[^1];
        operation.MeanActionTimeMilliseconds = times.Average();
        operation.MedianActionTimeMilliseconds = Median(times);

        operation.BestActionsPerSecond = RatePerSecond(operation.BestActionTimeMilliseconds);
        operation.WorstActionsPerSecond = RatePerSecond(operation.WorstActionTimeMilliseconds);

        operation.BestJobDoneMilliseconds =
            operation.RecordCount * operation.BestActionTimeMilliseconds;
        operation.WorstJobDoneMilliseconds =
            operation.RecordCount * operation.WorstActionTimeMilliseconds;

        operation.MeanAllocatedBytes = operation.Samples.Count == 0
            ? 0
            : operation.Samples.Average(sample => (double)sample.AllocatedBytes);
        operation.MeanGen0 = operation.Samples.Average(sample => (double)sample.Gen0Collections);
        operation.MeanGen1 = operation.Samples.Average(sample => (double)sample.Gen1Collections);
        operation.MeanGen2 = operation.Samples.Average(sample => (double)sample.Gen2Collections);
    }

    private static double RatePerSecond(double actionTimeMilliseconds) =>
        actionTimeMilliseconds <= 0 ? 0 : 1000d / actionTimeMilliseconds;

    private static double Median(double[] sortedValues)
    {
        var middle = sortedValues.Length / 2;
        return sortedValues.Length % 2 == 0
            ? (sortedValues[middle - 1] + sortedValues[middle]) / 2d
            : sortedValues[middle];
    }

    private static int[] GetDistributedPositions(int recordCount, int slotNumerator, int slotDenominator)
    {
        if (recordCount < ActionsPerOperation * 5)
            throw new ArgumentOutOfRangeException(nameof(recordCount));

        var positions = new int[ActionsPerOperation];

        for (var index = 0; index < ActionsPerOperation; index++)
        {
            var start = (long)index * recordCount / ActionsPerOperation;
            var end = (long)(index + 1) * recordCount / ActionsPerOperation;
            var width = end - start;
            var offset = width * slotNumerator / slotDenominator;
            positions[index] = checked((int)(start + offset));
        }

        if (positions.Distinct().Count() != ActionsPerOperation)
            throw new InvalidOperationException("Distributed sample positions are not unique.");

        return positions;
    }

    private static void InsertInitialRecords(
        IBenchmarkStore table,
        int count,
        Stopwatch preparationTimer = null)
    {
        for (var key = 0; key < count; key++)
        {
            table.Insert(key * 2, InitialPayload);
            if (preparationTimer != null && preparationTimer.Elapsed >= PreparationTimeout)
            {
                throw new PreparationTimeoutException(
                    insertedRecordCount: key + 1,
                    expectedRecordCount: count,
                    elapsed: preparationTimer.Elapsed);
            }
        }
    }

    private static void WarmUp(string provider, string root)
    {
        Directory.CreateDirectory(root);
        try
        {
            using var table = CreateTable(provider, root);
            InsertInitialRecords(table, WarmupRecordCount);

            var find = GetDistributedPositions(WarmupRecordCount, 1, 5);
            var update = GetDistributedPositions(WarmupRecordCount, 2, 5);
            var insert = GetDistributedPositions(WarmupRecordCount, 3, 5);
            var delete = GetDistributedPositions(WarmupRecordCount, 4, 5);

            foreach (var position in find)
                _ = table.Find(position * 2);
            foreach (var position in update)
                table.Update(new BenchmarkRecord { Id = position * 2, Payload = InitialPayload },
                    value => value.Payload = UpdatedPayload);
            foreach (var position in insert)
                table.Insert(position * 2 + 1, InsertedPayload);
            foreach (var position in delete.OrderByDescending(value => value))
                table.Delete(new BenchmarkRecord { Id = position * 2, Payload = InitialPayload });

            if (table.Count != WarmupRecordCount)
                throw new InvalidOperationException("Warm-up table did not return to its original record count.");
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    private static IBenchmarkStore CreateTable(string provider, string root)
    {
        Directory.CreateDirectory(root);
        if (provider == "cdn-table")
        {
            DataRegister.Register = new MemoryRegister<object>();
            DataRegister.AutoSave = true;
        }

        var uniqueName = $"{provider}-{Guid.NewGuid():N}";
        var storagePath = Path.Combine(root, uniqueName);
        Func<BenchmarkRecord, int> getKey = value => value.Id;

        switch (provider)
        {
            case "array-table":
                return new MonsajemBenchmarkStore(
                    new ArrayTable<BenchmarkRecord, int>(getKey, IsUpdateAble: false));
            case "directory-table":
                Directory.CreateDirectory(storagePath);
                return new MonsajemBenchmarkStore(
                    new DirectoryTable<BenchmarkRecord, int>(storagePath, getKey, IsUpdateAble: false));
            case "keyvalue-dirbased":
                return new MonsajemBenchmarkStore(
                    new Monsajem_Incs.Database.KeyValue.DirBased.Table<BenchmarkRecord, int>(
                        storagePath, getKey, IsUpdatAble: false));
            case "stream-table":
            {
                var stream = new FileStream(
                    Path.Combine(root, uniqueName + ".stream"),
                    FileMode.Create,
                    FileAccess.ReadWrite,
                    FileShare.None);
                try
                {
                    return new MonsajemBenchmarkStore(
                        new StreamTable<BenchmarkRecord, int>(uniqueName, stream, getKey, IsUpdateAble: false),
                        stream);
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }
            }
            case "cdn-table":
                return new MonsajemBenchmarkStore(
                    new CDNTable<BenchmarkRecord, int>(uniqueName, getKey));
            case "lite-db":
                return new LiteDbBenchmarkStore(storagePath + ".db");
            default:
                throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown provider.");
        }
    }

    private static void ValidateProvider(string provider)
    {
        string[] allowed =
        [
            "array-table", "directory-table", "keyvalue-dirbased",
            "stream-table", "cdn-table", "lite-db"
        ];
        if (!allowed.Contains(provider, StringComparer.Ordinal))
            throw new ArgumentException($"Unknown provider '{provider}'.");
    }

    private static void SaveResult(string output, BenchmarkResult result)
    {
        var fullOutputPath = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(fullOutputPath)!);
        var temporaryPath = fullOutputPath + ".tmp";
        File.WriteAllText(
            temporaryPath,
            System.Text.Json.JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
        File.Move(temporaryPath, fullOutputPath, overwrite: true);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Cleanup is intentionally best-effort and outside the measured operations.
        }
    }

    private sealed class PreparationTimeoutException : Exception
    {
        public PreparationTimeoutException(
            int insertedRecordCount,
            int expectedRecordCount,
            TimeSpan elapsed)
            : base(
                $"Initial dataset preparation exceeded the 5-minute limit after " +
                $"{insertedRecordCount:N0} of {expectedRecordCount:N0} records. " +
                "This provider/count run was skipped; subsequent runs will continue.")
        {
            InsertedRecordCount = insertedRecordCount;
            ExpectedRecordCount = expectedRecordCount;
            Elapsed = elapsed;
        }

        public int InsertedRecordCount { get; }
        public int ExpectedRecordCount { get; }
        public TimeSpan Elapsed { get; }
    }

    private interface IBenchmarkStore : IDisposable
    {
        int Count { get; }
        BenchmarkRecord Find(int key);
        void Update(BenchmarkRecord oldValue, Action<BenchmarkRecord> update);
        void Insert(int key, string payload);
        void Delete(BenchmarkRecord oldValue);
    }

    private sealed class MonsajemBenchmarkStore : IBenchmarkStore
    {
        private readonly Table<BenchmarkRecord, int> _table;
        private readonly IDisposable? _owner;

        public MonsajemBenchmarkStore(Table<BenchmarkRecord, int> table, IDisposable? owner = null)
        {
            _table = table;
            _owner = owner;
        }

        public int Count => _table.KeysInfo.Keys.Length;
        public BenchmarkRecord Find(int key) => _table.GetItemOrDefaultItem(key)?.Value;
        public void Update(BenchmarkRecord oldValue, Action<BenchmarkRecord> update) => _table.Update(oldValue, update);
        public void Insert(int key, string payload) => _table.Insert(value =>
        {
            value.Id = key;
            value.Payload = payload;
        });
        public void Delete(BenchmarkRecord oldValue) => _table.Delete(oldValue);

        public void Dispose()
        {
            if (_table is IDisposable tableDisposable)
                tableDisposable.Dispose();
            if (_owner is not null && !ReferenceEquals(_owner, _table))
                _owner.Dispose();
        }
    }

    private sealed class LiteDbBenchmarkStore : IBenchmarkStore
    {
        private readonly LiteDatabase _database;
        private readonly ILiteCollection<BsonDocument> _records;

        public LiteDbBenchmarkStore(string filePath)
        {
            _database = new LiteDatabase(
                $"Filename={Path.GetFullPath(filePath)};Connection=Direct");
            // Every inserted BsonDocument supplies _id explicitly, including integer key 0.
            // LiteDB therefore does not need to generate an automatic ID for this collection.
            _records = _database.GetCollection("records");
        }

        public int Count => _records.Count();

        public BenchmarkRecord Find(int key)
        {
            var document = _records.FindById(key);
            return document is null
                ? null
                : new BenchmarkRecord
                {
                    Id = document["_id"].AsInt32,
                    Payload = document["Payload"].AsString
                };
        }

        public void Update(BenchmarkRecord oldValue, Action<BenchmarkRecord> update)
        {
            var document = _records.FindById(oldValue.Id);
            if (document is null)
                throw new InvalidOperationException($"LiteDB record {oldValue.Id} was not found.");

            var value = new BenchmarkRecord
            {
                Id = document["_id"].AsInt32,
                Payload = document["Payload"].AsString
            };
            update(value);
            document["Payload"] = value.Payload;

            if (!_records.Update(document))
                throw new InvalidOperationException($"LiteDB record {oldValue.Id} could not be updated.");
        }

        public void Insert(int key, string payload) =>
            _records.Insert(new BsonDocument
            {
                ["_id"] = key,
                ["Payload"] = payload
            });

        public void Delete(BenchmarkRecord oldValue)
        {
            if (!_records.Delete(oldValue.Id))
                throw new InvalidOperationException($"LiteDB record {oldValue.Id} could not be deleted.");
        }

        public void Dispose() => _database.Dispose();
    }

}

internal sealed class BenchmarkRecord
{
    public int Id;
    public string Payload;
    public BenchmarkRecord() { }
}

internal sealed class ActionSample
{
    public int Index { get; set; }
    public int RecordId { get; set; }
    public long ElapsedTicks { get; set; }
    public double ElapsedMilliseconds { get; set; }
    public long AllocatedBytes { get; set; }
    public int Gen0Collections { get; set; }
    public int Gen1Collections { get; set; }
    public int Gen2Collections { get; set; }
}

internal sealed class OperationResult
{
    public string Name { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public int RecordCount { get; set; }
    public int ExpectedActions { get; set; }
    public int CompletedActions { get; set; }
    public List<ActionSample> Samples { get; set; } = [];
    public double BestActionTimeMilliseconds { get; set; }
    public double WorstActionTimeMilliseconds { get; set; }
    public double MeanActionTimeMilliseconds { get; set; }
    public double MedianActionTimeMilliseconds { get; set; }
    public double BestActionsPerSecond { get; set; }
    public double WorstActionsPerSecond { get; set; }
    public double BestJobDoneMilliseconds { get; set; }
    public double WorstJobDoneMilliseconds { get; set; }
    public double MeanAllocatedBytes { get; set; }
    public double MeanGen0 { get; set; }
    public double MeanGen1 { get; set; }
    public double MeanGen2 { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset CompletedUtc { get; set; }
    public string? Error { get; set; }
}

internal sealed class BenchmarkResult
{
    public string Provider { get; set; } = "";
    public int RecordCount { get; set; }
    public int ExpectedActionsPerOperation { get; set; }
    public string Status { get; set; } = "Running";
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset CompletedUtc { get; set; }
    public string OperatingSystem { get; set; } = "";
    public string Runtime { get; set; } = "";
    public string Machine { get; set; } = "";
    public string CpuName { get; set; } = "";
    public string RamGb { get; set; } = "";
    public int ProcessorCount { get; set; }
    public string Commit { get; set; } = "";
    public int PreparedRecordCount { get; set; }
    public int FinalRecordCount { get; set; }
    public double PreparationMilliseconds { get; set; }
    public List<OperationResult> Operations { get; set; } = [];
    public string? Error { get; set; }
}
