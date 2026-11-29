using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StatsTool.Data
{
    internal class ComparisonsService
    {
        public sealed class ComparisonsDataset
        {
            public List<DateTime> RecordedWeeks { get; init; } = new();
            public Dictionary<string, ProductMeta> Products { get; init; } = new();
            // Key: WeekStart -> (Key: ProductId -> Quantity)
            public Dictionary<DateTime, Dictionary<string, int>> WeeklySalesById { get; init; } = new();
        }

        public sealed class ProductMeta
        {
            public string ProductId { get; init; } = "";
            public string DisplayName { get; init; } = "";
        }

        public sealed class ProductComparisonRow
        {
            public string ProductId { get; init; } = "";
            public string ProductName { get; init; } = "";
            public int? CurrentRecordedUnits { get; init; }
            public int? SelectedRecordedUnits { get; init; }
            public int CurrentEffectiveUnits => CurrentRecordedUnits ?? 0;
            public int SelectedEffectiveUnits => SelectedRecordedUnits ?? 0;
            public int Difference => CurrentEffectiveUnits - SelectedEffectiveUnits;
        }

        public sealed class ComparisonResult
        {
            public bool IsSuccess { get; init; }
            public string? ErrorMessage { get; init; }
            public DateTime CurrentWeekStart { get; init; }
            public DateTime SelectedWeekStart { get; init; }
            public int CurrentTotalUnits { get; init; }
            public int SelectedTotalUnits { get; init; }
            public int CurrentActiveProductCount { get; init; }
            public int SelectedActiveProductCount { get; init; }
            public int TotalDifference { get; init; }
            public double? PercentageChange { get; init; }
            public string Interpretation { get; init; } = "";
            public string LargestIncreaseSummary { get; init; } = "";
            public int ChartMaxUnits { get; init; }
            public List<ProductComparisonRow> ProductRows { get; init; } = new();
        }

        public static ComparisonsDataset LoadAccountDataset(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return new ComparisonsDataset();

            var productRows = DatabaseService.GetProducts(userId);
            var weeklyRows = DatabaseService.GetWeeklySales(userId);

            bool hasDuplicateNames = productRows
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Any(g => g.Count() > 1);

            var products = new Dictionary<string, ProductMeta>();
            foreach (var p in productRows)
            {
                string displayName = hasDuplicateNames && !string.IsNullOrWhiteSpace(p.Unit)
                    ? $"{p.Name} — {p.Unit}"
                    : p.Name;

                products[p.Id] = new ProductMeta
                {
                    ProductId = p.Id,
                    DisplayName = displayName
                };
            }

            // Fallback in case a historical weekly row exists for a product not in productRows
            foreach (var w in weeklyRows)
            {
                if (!products.ContainsKey(w.ProductId))
                {
                    products[w.ProductId] = new ProductMeta
                    {
                        ProductId = w.ProductId,
                        DisplayName = w.ProductName
                    };
                }
            }

            var weeklyById = new Dictionary<DateTime, Dictionary<string, int>>();
            foreach (var row in weeklyRows)
            {
                if (!weeklyById.TryGetValue(row.WeekStart, out var weekMap))
                {
                    weekMap = new Dictionary<string, int>();
                    weeklyById[row.WeekStart] = weekMap;
                }

                weekMap[row.ProductId] = row.Quantity;
            }

            var recordedWeeks = weeklyById.Keys
                .OrderByDescending(d => d)
                .ToList();

            return new ComparisonsDataset
            {
                RecordedWeeks = recordedWeeks,
                Products = products,
                WeeklySalesById = weeklyById
            };
        }

        public static ComparisonResult Compare(
            ComparisonsDataset dataset,
            DateTime? currentWeekStart,
            DateTime? selectedWeekStart,
            Func<DateTime, string> weekFormatter)
        {
            if (currentWeekStart == null)
            {
                return new ComparisonResult
                {
                    IsSuccess = false,
                    ErrorMessage = "Please choose a current reporting week."
                };
            }

            if (!dataset.WeeklySalesById.TryGetValue(currentWeekStart.Value, out var currentWeekMap))
            {
                return new ComparisonResult
                {
                    IsSuccess = false,
                    ErrorMessage = $"There are no recorded sales for {weekFormatter(currentWeekStart.Value)}."
                };
            }

            if (selectedWeekStart == null)
            {
                return new ComparisonResult
                {
                    IsSuccess = false,
                    ErrorMessage = "Choose an earlier recorded week to compare."
                };
            }

            if (selectedWeekStart.Value >= currentWeekStart.Value ||
                !dataset.WeeklySalesById.TryGetValue(selectedWeekStart.Value, out var selectedWeekMap))
            {
                return new ComparisonResult
                {
                    IsSuccess = false,
                    ErrorMessage = "The comparison week must be an earlier week with recorded sales."
                };
            }

            var unionProductIds = currentWeekMap.Keys
                .Union(selectedWeekMap.Keys)
                .ToList();

            var rows = unionProductIds
                .Select(id =>
                {
                    string name = dataset.Products.TryGetValue(id, out var meta)
                        ? meta.DisplayName
                        : id;

                    int? currentQty = currentWeekMap.TryGetValue(id, out int cVal) ? cVal : null;
                    int? selectedQty = selectedWeekMap.TryGetValue(id, out int sVal) ? sVal : null;

                    return new ProductComparisonRow
                    {
                        ProductId = id,
                        ProductName = name,
                        CurrentRecordedUnits = currentQty,
                        SelectedRecordedUnits = selectedQty
                    };
                })
                .OrderByDescending(r => r.CurrentEffectiveUnits)
                .ThenBy(r => r.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int currentTotal = currentWeekMap.Values.Sum();
            int selectedTotal = selectedWeekMap.Values.Sum();
            int difference = currentTotal - selectedTotal;

            double? percentage = selectedTotal == 0
                ? null
                : difference * 100.0 / selectedTotal;

            string interpretation;
            if (selectedTotal == 0)
            {
                interpretation =
                    "The selected week recorded zero units. " +
                    "A percentage change cannot be calculated using a zero baseline.";
            }
            else if (difference > 0)
            {
                interpretation =
                    $"The current week recorded {difference:N0} more units sold " +
                    $"than the selected week, an increase of {Math.Abs(percentage!.Value):F1}%.";
            }
            else if (difference < 0)
            {
                interpretation =
                    $"The current week recorded {Math.Abs(difference):N0} fewer units " +
                    $"sold than the selected week, a decrease of {Math.Abs(percentage!.Value):F1}%.";
            }
            else
            {
                interpretation = "Both weeks recorded the same total number of units sold.";
            }

            var topIncrease = rows
                .Where(r => r.Difference > 0)
                .OrderByDescending(r => r.Difference)
                .ThenBy(r => r.ProductName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            string largestIncreaseSummary = topIncrease != null
                ? $"Largest Increase: {topIncrease.ProductName} (+{topIncrease.Difference:N0} units)"
                : "Largest Increase: No product recorded an increase.";

            int chartMax = Math.Max(
                1,
                Math.Max(
                    rows.Select(r => r.CurrentEffectiveUnits).DefaultIfEmpty().Max(),
                    rows.Select(r => r.SelectedEffectiveUnits).DefaultIfEmpty().Max()));

            return new ComparisonResult
            {
                IsSuccess = true,
                CurrentWeekStart = currentWeekStart.Value,
                SelectedWeekStart = selectedWeekStart.Value,
                CurrentTotalUnits = currentTotal,
                SelectedTotalUnits = selectedTotal,
                CurrentActiveProductCount = currentWeekMap.Values.Count(n => n > 0),
                SelectedActiveProductCount = selectedWeekMap.Values.Count(n => n > 0),
                TotalDifference = difference,
                PercentageChange = percentage,
                Interpretation = interpretation,
                LargestIncreaseSummary = largestIncreaseSummary,
                ChartMaxUnits = chartMax,
                ProductRows = rows
            };
        }
    }
}
