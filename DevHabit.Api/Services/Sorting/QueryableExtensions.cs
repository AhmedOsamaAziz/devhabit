using System.Linq.Dynamic.Core;

namespace DevHabit.Api.Services.Sorting;

public static class QueryableExtensions
{
    public static IQueryable<T> ApplySort<T>(
        this IQueryable<T> query,
        string? sort,
        // will be getting through our sort mapping provider
        SortMapping[] mappings,
        string defaultOrderBy = "Id")
    {
        if (string.IsNullOrWhiteSpace(sort))
        {
            return query.OrderBy(defaultOrderBy);
        }
        
        string[] sortFields = sort.Split(",")
            .Select(f => f.Trim())
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .ToArray();

        List<string> orderByPart = new List<string>();
        foreach (string field in sortFields)
        {
            (string? sortField, bool isDescending) = ParseSortField(field);
            SortMapping mapping = mappings.FirstOrDefault(m => 
                m.SortField.Equals(sortField, StringComparison.OrdinalIgnoreCase));

            string direction = (isDescending, mapping!.Reverse) switch
            {
                (false, false) => "ASC",
                (false, true) => "DESC",
                (true, false) => "DESC",
                (true, true) => "ASC"
            };
            
            orderByPart.Add($"{mapping.PropertyName} {direction}");
        }
        
        string orderBy = string.Join(",", orderByPart);
        return query.OrderBy(orderBy);
    }
    
    private static (string SortField, bool IsDescending) ParseSortField(string field)
    {
        string[] parts = field.Split(' ');
        string sortField = parts[0];
        bool isDescending = parts.Length > 1 &&
                            parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);

        return (sortField, isDescending);
    }
}