namespace ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CountStatus>))]
public enum CountStatus
{
    /// <summary>People are counting; the expected quantities are hidden from them.</summary>
    Counting = 1,

    /// <summary>The count is closed: the expected quantities and the differences show, for someone to approve.</summary>
    Review = 2,

    /// <summary>The differences are posted as an adjustment.</summary>
    Approved = 3,

    /// <summary>Dropped; nothing was posted. The number stays used.</summary>
    Cancelled = 4
}

/// <summary>What a counter typed: a line of the sheet, found by item, location and batch or serial number.</summary>
/// <param name="Lot">The batch code or serial number of a tracked item; left out otherwise.</param>
/// <param name="Expiry">For a batch the system does not hold yet: its expiry date.</param>
/// <param name="Counted">What was found; zero when there is none. Left out, the line is not counted yet.</param>
public sealed record CountInput(string? Item, string? Location, string? Lot, DateOnly? Expiry, decimal? Counted);

public sealed class StockCountLine
{
    private StockCountLine() { } // EF Core

    internal StockCountLine(int number, string item, string location, string lot, DateOnly? expiry, decimal expected, bool fromSnapshot) =>
        (LineNumber, ItemCode, LocationCode, Lot, ExpiryDate, Expected, FromSnapshot) = (number, item, location, lot, expiry, expected, fromSnapshot);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public string LocationCode { get; private set; } = "";

    /// <summary>The batch code or serial number; empty for an item that is not tracked.</summary>
    public string Lot { get; private set; } = "";

    public DateOnly? ExpiryDate { get; private set; }

    /// <summary>What the system held when the count started (zero for something the counters found that it did not list).</summary>
    public decimal Expected { get; private set; }

    public decimal? Counted { get; private set; }

    /// <summary>Listed when the count started; a line a counter added is not.</summary>
    public bool FromSnapshot { get; private set; }

    public decimal Difference => (Counted ?? 0) - Expected;

    internal void Count(decimal? counted) => Counted = counted;
}

/// <summary>
/// A stock count of one warehouse, or of one of its locations. Starting it copies what the system holds there (item, batch
/// or serial number, quantity); people count and enter what they find without seeing that; when it is closed the
/// differences show, and approving it posts them as one adjustment. The differences are counted minus what was held when it
/// started, so stock that moved while people counted is not undone.
/// </summary>
public sealed class StockCount : AggregateRoot<int>, ITenantOwned
{
    public const int MaxLines = 5000;
    public const int NotesMaxLength = 500;

    private readonly List<StockCountLine> _lines = [];

    private StockCount() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Number { get; private set; } = "";
    public string WarehouseCode { get; private set; } = "";

    /// <summary>Null: the whole warehouse.</summary>
    public string? LocationCode { get; private set; }

    public CountStatus Status { get; private set; }
    public string? Notes { get; private set; }
    public string? StartedBy { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>The adjustment that posted the differences: made when the count is approved (and kept if it could not be posted).</summary>
    public int? AdjustmentId { get; private set; }

    public string? AdjustmentNumber { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<StockCountLine> Lines => _lines;

    /// <summary>What the system holds: one entry per item, location and batch or serial number, with its quantity and expiry date.</summary>
    public sealed record Held(string Item, string Location, string Lot, DateOnly? Expiry, decimal Quantity);

    public static StockCount Start(string companyCode, string number, string warehouseCode, string? locationCode, string? notes, string? user, DateTimeOffset at, IReadOnlyList<Held> held)
    {
        if (held.Count > MaxLines)
            throw new DomainException($"{held.Count} items and batches are held there; a count takes at most {MaxLines}. Count one location at a time.");
        var text = notes?.Trim() ?? "";
        if (text.Length > NotesMaxLength) throw new DomainException($"Notes are at most {NotesMaxLength} characters.");

        var count = new StockCount
        {
            CompanyCode = companyCode, Number = number, WarehouseCode = Rules.Code(warehouseCode),
            LocationCode = string.IsNullOrWhiteSpace(locationCode) ? null : Rules.Code(locationCode),
            Status = CountStatus.Counting, Notes = text.Length == 0 ? null : text, StartedBy = user, StartedAt = at
        };
        var n = 0;
        foreach (var h in held.OrderBy(h => h.Item, StringComparer.Ordinal).ThenBy(h => h.Location, StringComparer.Ordinal).ThenBy(h => h.Lot, StringComparer.Ordinal))
            count._lines.Add(new StockCountLine(++n, h.Item, h.Location, h.Lot, h.Expiry, h.Quantity, true));
        return count;
    }

    /// <summary>
    /// What the counters typed. A line of the snapshot takes the quantity of the row that names it (no row, or none typed:
    /// not counted yet); a row the snapshot has no line for becomes a line of its own, found where the system held nothing.
    /// </summary>
    public void SaveCounts(IReadOnlyList<CountInput> rows)
    {
        RequireStatus(CountStatus.Counting, "counted");
        if (rows.Count > MaxLines) throw new DomainException($"A count takes at most {MaxLines} lines.");

        var typed = new Dictionary<(string, string, string), (decimal? Counted, DateOnly? Expiry)>();
        var order = new List<(string Item, string Location, string Lot)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            string item, location, lot;
            try
            {
                item = Rules.Code(row.Item, 30);
                location = Rules.Code(row.Location);
                lot = string.IsNullOrWhiteSpace(row.Lot) ? "" : Rules.Lot(row.Lot, "batch code or serial number");
            }
            catch (DomainException)
            {
                throw new DomainException($"Line {i + 1}: choose the item and the location.");
            }
            if (row.Counted is < 0) throw new DomainException($"Line {i + 1}: a count is not negative.");
            if (row.Counted is { } c && (c > Rules.MaxAmount || decimal.Round(c, 4) != c)) throw new DomainException($"Line {i + 1}: a quantity has at most 4 decimals.");
            if (row.Expiry is { Year: < 1900 or > 2300 }) throw new DomainException($"Line {i + 1}: check the expiry date.");
            if (row.Expiry is not null && lot.Length == 0) throw new DomainException($"Line {i + 1}: an expiry date goes with a batch.");

            var key = (item, location, lot);
            if (typed.ContainsKey(key)) throw new DomainException($"Line {i + 1}: {item} {(lot.Length == 0 ? "" : lot + " ")}at {location} is on the sheet twice.");
            typed[key] = (row.Counted, row.Expiry);
            order.Add(key);
        }

        foreach (var line in _lines.Where(l => l.FromSnapshot))
            line.Count(typed.TryGetValue((line.ItemCode, line.LocationCode, line.Lot), out var found) ? found.Counted : null);

        _lines.RemoveAll(l => !l.FromSnapshot);
        var snapshot = _lines.Select(l => (l.ItemCode, l.LocationCode, l.Lot)).ToHashSet();
        var number = _lines.Count;
        foreach (var key in order.Where(k => !snapshot.Contains(k)))
        {
            var (counted, expiry) = typed[key];
            var line = new StockCountLine(++number, key.Item, key.Location, key.Lot, expiry, 0, false);
            line.Count(counted);
            _lines.Add(line);
        }
        if (_lines.Count > MaxLines) throw new DomainException($"A count takes at most {MaxLines} lines.");
        Version++;
    }

    /// <summary>Counting is over: every line has what was found, so the differences can be looked at.</summary>
    public void Close()
    {
        RequireStatus(CountStatus.Counting, "closed");
        var open = _lines.Count(l => l.Counted is null);
        if (open > 0) throw new DomainException($"{open} lines are not counted yet; enter 0 where nothing was found.");
        Status = CountStatus.Review;
        Version++;
    }

    public void Reopen()
    {
        RequireStatus(CountStatus.Review, "reopened");
        Status = CountStatus.Counting;
        Version++;
    }

    public void Cancel()
    {
        if (Status is CountStatus.Approved or CountStatus.Cancelled) throw new DomainException($"{Number} is {Status.ToString().ToLowerInvariant()}.");
        Status = CountStatus.Cancelled;
        Version++;
    }

    /// <summary>The adjustment is made (a draft that is posted next): remembered, so approving again finds it.</summary>
    public void AdjustmentMade(int id)
    {
        RequireStatus(CountStatus.Review, "approved");
        AdjustmentId = id;
    }

    /// <param name="adjustmentNumber">The adjustment's number; null when there was nothing to post.</param>
    public void Approved(string? adjustmentNumber)
    {
        RequireStatus(CountStatus.Review, "approved");
        (Status, AdjustmentNumber) = (CountStatus.Approved, adjustmentNumber);
        Version++;
    }

    /// <summary>The lines whose counted quantity is not what was expected.</summary>
    public IEnumerable<StockCountLine> Differences => _lines.Where(l => l.Counted is not null && l.Difference != 0);

    private void RequireStatus(CountStatus status, string what)
    {
        if (Status != status) throw new DomainException($"{Number} is {Status.ToString().ToLowerInvariant()}, so it cannot be {what}.");
    }
}

public sealed class StockCountSpec : SingleResultSpecification<StockCount>
{
    public StockCountSpec(string companyCode, int id) => Query.Where(c => c.CompanyCode == companyCode && c.Id == id);
}

public sealed class StockCountPageSpec : Specification<StockCount>
{
    public StockCountPageSpec(string companyCode, CountStatus? status, int skip, int take) =>
        Query.Where(c => c.CompanyCode == companyCode && (status == null || c.Status == status))
            .OrderByDescending(c => c.StartedAt).ThenByDescending(c => c.Id).Skip(skip).Take(take).AsNoTracking();
}

public sealed class StockCountCountSpec : Specification<StockCount>
{
    public StockCountCountSpec(string companyCode, CountStatus? status) =>
        Query.Where(c => c.CompanyCode == companyCode && (status == null || c.Status == status));
}

/// <summary>What the system holds in a warehouse (or one location), as a snapshot of the balances.</summary>
public sealed class HeldBalancesSpec : Specification<StockBalance>
{
    public HeldBalancesSpec(string companyCode, string warehouseCode, string? locationCode)
    {
        Query.Where(b => b.CompanyCode == companyCode && b.WarehouseCode == warehouseCode && b.Quantity != 0);
        if (locationCode is not null) Query.Where(b => b.LocationCode == locationCode);
        Query.AsNoTracking();
    }
}
