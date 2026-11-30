using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using RouteWatch.Core;
using RouteWatch.Desktop;
using Xunit;

namespace RouteWatch.Tests;

public sealed class ShipmentTests
{
    [Fact]
    public async Task TC01_ValidResponseStoresFieldsAndRejectsAnotherBranch()
    {
        await using var env = new TestEnvironment();
        await env.Service.InitializeAsync();
        env.Handler.Body = TestEnvironment.Fixture("branch-001.json");

        var received = await env.Service.RefreshAsync("http://example.test", "BR-001");

        Assert.Equal(2, received);
        Assert.Equal("/api/shipments", env.Handler.LastRequest!.AbsolutePath);
        Assert.Contains("branchCode=BR-001", env.Handler.LastRequest.Query);
        var shipments = await env.Service.GetBranchAsync("BR-001");
        Assert.Collection(shipments,
            shipment =>
            {
                Assert.Equal("TRACK-01", shipment.TrackingNumber);
                Assert.Equal("BR-001", shipment.BranchCode);
                Assert.Equal("Cagayan de Oro", shipment.Origin);
                Assert.Equal("Valencia", shipment.Destination);
                Assert.Equal("Pending", shipment.Status);
                Assert.Equal(DateTimeOffset.Parse("2026-11-10T08:30:00Z", CultureInfo.InvariantCulture), shipment.LastUpdatedUtc);
            },
            shipment =>
            {
                Assert.Equal("TRACK-02", shipment.TrackingNumber);
                Assert.Equal("BR-001", shipment.BranchCode);
                Assert.Equal("Depot, North", shipment.Origin);
                Assert.Equal("Dock \"A\"", shipment.Destination);
                Assert.Equal("InTransit", shipment.Status);
                Assert.Equal(DateTimeOffset.Parse("2026-11-10T09:15:00Z", CultureInfo.InvariantCulture), shipment.LastUpdatedUtc);
            });

        var before = Snapshot(shipments);
        env.Handler.Body = TestEnvironment.Fixture("branch-002.json");
        await Assert.ThrowsAsync<InvalidDataException>(() => env.Service.RefreshAsync("http://example.test", "BR-001"));
        Assert.Equal(before, Snapshot(await env.Service.GetBranchAsync("BR-001")));
        Assert.Empty(await env.Service.GetBranchAsync("BR-002"));
    }

    [Fact]
    public async Task TC02_HttpFailureDoesNotChangeSavedRecords()
    {
        await using var env = new TestEnvironment();
        await SeedBranch001Async(env);
        var before = Snapshot(await env.Service.GetBranchAsync("BR-001"));
        env.Handler.Status = HttpStatusCode.InternalServerError;
        env.Handler.Body = "{\"branchCode\":\"BR-001\",\"shipments\":[]}";

        await Assert.ThrowsAsync<HttpRequestException>(() => env.Service.RefreshAsync("http://example.test", "BR-001"));

        Assert.Equal(before, Snapshot(await env.Service.GetBranchAsync("BR-001")));
    }

    [Fact]
    public async Task TC03_InvalidJsonDoesNotChangeSavedRecords()
    {
        await using var env = new TestEnvironment();
        await SeedBranch001Async(env);
        var before = Snapshot(await env.Service.GetBranchAsync("BR-001"));
        env.Handler.Body = TestEnvironment.Fixture("invalid.json");

        await Assert.ThrowsAsync<InvalidDataException>(() => env.Service.RefreshAsync("http://example.test", "BR-001"));

        Assert.Equal(before, Snapshot(await env.Service.GetBranchAsync("BR-001")));
    }

    [Fact]
    public async Task TC04_RefreshIsIdempotentUpdatesExistingAndKeepsOmittedRecords()
    {
        await using var env = new TestEnvironment();
        await env.Service.InitializeAsync();
        env.Handler.Body = TestEnvironment.Fixture("branch-001.json");
        Assert.Equal(2, await env.Service.RefreshAsync("http://example.test", "BR-001"));
        Assert.Equal(2, (await env.Service.GetBranchAsync("BR-001")).Count);

        Assert.Equal(2, await env.Service.RefreshAsync("http://example.test", "BR-001"));
        var afterRepeat = await env.Service.GetBranchAsync("BR-001");
        Assert.Equal(2, afterRepeat.Count);
        Assert.Equal(2, afterRepeat.Select(s => (s.BranchCode, s.TrackingNumber)).Distinct().Count());

        env.Handler.Body = TestEnvironment.Fixture("branch-001-update.json");
        Assert.Equal(2, await env.Service.RefreshAsync("http://example.test", "BR-001"));
        var afterUpdate = await env.Service.GetBranchAsync("BR-001");
        Assert.Equal(3, afterUpdate.Count);
        var updated = Assert.Single(afterUpdate, s => s.TrackingNumber == "TRACK-01");
        Assert.Equal("Delivered", updated.Status);
        Assert.Equal(DateTimeOffset.Parse("2026-11-12T10:00:00Z", CultureInfo.InvariantCulture), updated.LastUpdatedUtc);
        var omitted = Assert.Single(afterUpdate, s => s.TrackingNumber == "TRACK-02");
        Assert.Equal("InTransit", omitted.Status);
        Assert.Equal("Depot, North", omitted.Origin);
        Assert.Contains(afterUpdate, s => s.TrackingNumber == "TRACK-03" && s.Status == "Exception");

        env.Handler.Body = TestEnvironment.Fixture("empty-001.json");
        Assert.Equal(0, await env.Service.RefreshAsync("http://example.test", "BR-001"));
        Assert.Equal(Snapshot(afterUpdate), Snapshot(await env.Service.GetBranchAsync("BR-001")));
    }

    [Fact]
    public async Task TC05_BranchQueriesFilteringAndSummariesStayIsolated()
    {
        await using var env = new TestEnvironment();
        await env.Service.InitializeAsync();
        env.Handler.Body = TestEnvironment.Fixture("branch-001.json");
        await env.Service.RefreshAsync("http://example.test", "BR-001");
        env.Handler.Body = TestEnvironment.Fixture("branch-002.json");
        await env.Service.RefreshAsync("http://example.test", "BR-002");

        var firstBranch = await env.Service.GetBranchAsync("BR-001");
        var secondBranch = await env.Service.GetBranchAsync("BR-002");
        Assert.Equal(2, firstBranch.Count);
        Assert.All(firstBranch, s => Assert.Equal("BR-001", s.BranchCode));
        Assert.Equal("Cagayan de Oro", Assert.Single(firstBranch, s => s.TrackingNumber == "TRACK-01").Origin);
        var secondShipment = Assert.Single(secondBranch);
        Assert.Equal("BR-002", secondShipment.BranchCode);
        Assert.Equal("Davao", secondShipment.Origin);
        Assert.Empty(await env.Service.GetBranchAsync("BR-003"));

        Assert.Equal(new[] { "TRACK-02" }, ShipmentReports.Filter(firstBranch, "InTransit").Select(s => s.TrackingNumber));
        Assert.Equal(new[] { "TRACK-01" }, ShipmentReports.Filter(secondBranch, "Delivered").Select(s => s.TrackingNumber));
        var firstSummary = ShipmentReports.Summarize(ShipmentReports.Filter(firstBranch, "All"));
        var secondSummary = ShipmentReports.Summarize(ShipmentReports.Filter(secondBranch, "All"));
        Assert.Equal(new ShipmentSummary(2, 1, 1, 0, 0), firstSummary);
        Assert.Equal(new ShipmentSummary(1, 0, 0, 1, 0), secondSummary);
    }

    [Fact]
    public async Task TC06_StatusFilterChangesRowsButNotWholeBranchSummary()
    {
        await using var env = new TestEnvironment();
        await SeedBranch001Async(env);
        var viewModel = new MainViewModel(env.Service) { BranchCode = "BR-001" };

        await viewModel.LoadCommand.ExecuteAsync(null);
        Assert.Equal(2, viewModel.VisibleCount);
        Assert.Equal(2, viewModel.TotalCount);
        Assert.Equal(1, viewModel.PendingCount);
        Assert.Equal(1, viewModel.InTransitCount);

        viewModel.SelectedStatus = "InTransit";
        Assert.Equal(new[] { "TRACK-02" }, viewModel.VisibleShipments.Select(s => s.TrackingNumber));
        Assert.Equal(1, viewModel.VisibleCount);
        Assert.Equal(2, viewModel.TotalCount);
        Assert.Equal(1, viewModel.PendingCount);
        Assert.Equal(1, viewModel.InTransitCount);

        viewModel.SelectedStatus = "All";
        Assert.Equal(new[] { "TRACK-01", "TRACK-02" }, viewModel.VisibleShipments.Select(s => s.TrackingNumber));
        Assert.Equal(2, viewModel.VisibleCount);
        Assert.Equal(2, viewModel.TotalCount);
    }

    [Fact]
    public void TC07_CsvPreservesColumnsValuesQuotesCommasAndNewlines()
    {
        var timestamp = DateTimeOffset.Parse("2026-11-30T12:34:56.1234567Z", CultureInfo.InvariantCulture);
        var shipment = new Shipment
        {
            TrackingNumber = "TRACK,07",
            BranchCode = "BR-001",
            Origin = "Depot, \"North\"\r\nWing 2",
            Destination = "Dock \"A\", East",
            Status = "InTransit",
            LastUpdatedUtc = timestamp
        };
        var csv = ShipmentReports.Csv([shipment]);

        using var parser = new TextFieldParser(new MemoryStream(Encoding.UTF8.GetBytes(csv)))
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");
        Assert.Equal(new[] { "TrackingNumber", "Origin", "Destination", "Status", "LastUpdatedUtc" }, parser.ReadFields());
        Assert.Equal(new[]
        {
            "TRACK,07", "Depot, \"North\"\r\nWing 2", "Dock \"A\", East", "InTransit",
            "2026-11-30T12:34:56.1234567Z"
        }, parser.ReadFields());
        Assert.Null(parser.ReadFields());
    }

    [Fact]
    public async Task TC08_FileBackedRecordsRemainAvailableThroughANewService()
    {
        await using var env = new TestEnvironment();
        await SeedBranch001Async(env);
        var expected = Snapshot(await env.Service.GetBranchAsync("BR-001"));
        var reopenedOptions = new DbContextOptionsBuilder<ShipmentDb>()
            .UseSqlite($"Data Source={env.DatabasePath};Pooling=False")
            .Options;
        using var reopenedClient = new HttpClient(new FakeHttpHandler());
        var reopenedService = new ShipmentService(reopenedClient, reopenedOptions);

        await reopenedService.InitializeAsync();
        Assert.Equal(expected, Snapshot(await reopenedService.GetBranchAsync("BR-001")));
    }

    [Fact]
    public async Task LegacyDatabaseUpgradeKeepsLatestDuplicateAndAddsUniqueIdentityIndex()
    {
        await using var env = new TestEnvironment();
        await using (var legacyDb = new ShipmentDb(env.Options))
        {
            await legacyDb.Database.EnsureCreatedAsync();
            await legacyDb.Database.ExecuteSqlRawAsync("DROP INDEX \"IX_Shipments_BranchCode_TrackingNumber\"");
            await legacyDb.Database.ExecuteSqlRawAsync(
                "CREATE INDEX \"IX_Shipments_BranchCode_TrackingNumber\" ON \"Shipments\" (\"BranchCode\", \"TrackingNumber\")");
            legacyDb.Shipments.AddRange(
                new Shipment
                {
                    BranchCode = "BR-777", TrackingNumber = "LEGACY-01", Origin = "Old origin",
                    Destination = "Old destination", Status = "Pending",
                    LastUpdatedUtc = DateTimeOffset.Parse("2026-11-10T08:00:00Z", CultureInfo.InvariantCulture)
                },
                new Shipment
                {
                    BranchCode = "BR-777", TrackingNumber = "LEGACY-01", Origin = "Updated origin",
                    Destination = "Updated destination", Status = "Delivered",
                    LastUpdatedUtc = DateTimeOffset.Parse("2026-11-11T08:00:00Z", CultureInfo.InvariantCulture)
                });
            await legacyDb.SaveChangesAsync();
        }

        await env.Service.InitializeAsync();

        var latest = Assert.Single(await env.Service.GetBranchAsync("BR-777"));
        Assert.Equal("Updated origin", latest.Origin);
        Assert.Equal("Delivered", latest.Status);
        await using var upgradedDb = new ShipmentDb(env.Options);
        var identityIndexIsUnique = await upgradedDb.Database.SqlQueryRaw<int>(
                "SELECT \"unique\" AS \"Value\" FROM pragma_index_list('Shipments') WHERE \"name\" = 'IX_Shipments_BranchCode_TrackingNumber'")
            .SingleAsync();
        Assert.Equal(1, identityIndexIsUnique);
    }

    private static async Task SeedBranch001Async(TestEnvironment env)
    {
        await env.Service.InitializeAsync();
        env.Handler.Status = HttpStatusCode.OK;
        env.Handler.Body = TestEnvironment.Fixture("branch-001.json");
        Assert.Equal(2, await env.Service.RefreshAsync("http://example.test", "BR-001"));
    }

    private static ShipmentSnapshot[] Snapshot(IEnumerable<Shipment> shipments) => shipments
        .Select(s => new ShipmentSnapshot(s.TrackingNumber, s.BranchCode, s.Origin, s.Destination, s.Status, s.LastUpdatedUtc))
        .ToArray();

    private sealed record ShipmentSnapshot(
        string TrackingNumber,
        string BranchCode,
        string Origin,
        string Destination,
        string Status,
        DateTimeOffset LastUpdatedUtc);
}
