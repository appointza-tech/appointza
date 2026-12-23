namespace appointza.Utils
{
    /// <summary>
    /// Optional, backwards-compatible list paging. Unspecified requests still receive a safety cap
    /// so a single Select cannot dump unbounded rows into memory.
    /// </summary>
    public static class ListPaging
    {
        public const int DefaultPageSize = 200;
        public const int MaxPageSize = 500;
        public const int FilesDefaultPageSize = 50;
        public const int FilesMaxPageSize = 100;

        public static (int page, int pageSize, int offset) Normalize(
            int? page,
            int? pageSize,
            int defaultPageSize = DefaultPageSize,
            int maxPageSize = MaxPageSize)
        {
            var size = pageSize.GetValueOrDefault() <= 0 ? defaultPageSize : pageSize!.Value;
            if (size > maxPageSize) size = maxPageSize;
            var p = page.GetValueOrDefault() <= 0 ? 1 : page!.Value;
            var offset = (p - 1) * size;
            return (p, size, offset);
        }
    }
}
