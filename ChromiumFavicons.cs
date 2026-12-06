using System.Collections.Generic;

namespace FaviconCleaner;

internal sealed record FaviconEntry(string PageUrl, string IconUrl);

internal static class ChromiumFavicons
{
    internal static IReadOnlyList<FaviconEntry> Preview(string databasePath, DomainTarget domain)
    {
        using var db = new WinSqlite(databasePath, readOnly: true);
        using var rows = db.Prepare("""
            SELECT mapping.page_url, icon.url
            FROM main.icon_mapping AS mapping
            LEFT JOIN main.favicons AS icon ON icon.id = mapping.icon_id
            ORDER BY mapping.id
            """);
        var entries = new List<FaviconEntry>();
        while (rows.Step())
        {
            string pageUrl = rows.GetText(0);
            if (domain.Matches(pageUrl))
            {
                entries.Add(new FaviconEntry(pageUrl, rows.GetText(1)));
            }
        }

        return entries;
    }

    internal static long Clean(string databasePath, DomainTarget domain)
    {
        using var db = new WinSqlite(databasePath, readOnly: false);
        db.Execute("BEGIN IMMEDIATE");
        var matchingIds = new List<long>();
        using (var rows = db.Prepare("SELECT id, page_url FROM main.icon_mapping"))
        {
            while (rows.Step())
            {
                if (domain.Matches(rows.GetText(1)))
                {
                    matchingIds.Add(rows.GetInt64(0));
                }
            }
        }

        if (matchingIds.Count == 0)
        {
            db.Execute("COMMIT");
            return 0;
        }

        db.Execute("CREATE TEMP TABLE target_mappings (id INTEGER PRIMARY KEY)");
        using (var insert = db.Prepare("INSERT INTO temp.target_mappings (id) VALUES (?1)"))
        {
            foreach (long id in matchingIds)
                insert.Execute(id);
        }

        db.Execute("CREATE TEMP TABLE target_icons (id INTEGER PRIMARY KEY)");
        db.Execute("""
            INSERT INTO temp.target_icons (id)
            SELECT DISTINCT icon_id
            FROM main.icon_mapping
            WHERE id IN (SELECT id FROM temp.target_mappings) AND icon_id IS NOT NULL
            """);

        db.Execute("DELETE FROM main.icon_mapping WHERE id IN (SELECT id FROM temp.target_mappings)");

        // A single favicon can still be used by other pages after the target mappings are deleted.
        db.Execute("""
            DELETE FROM temp.target_icons
            WHERE EXISTS (SELECT 1 FROM main.icon_mapping WHERE icon_id = target_icons.id)
            """);
        db.Execute("DELETE FROM main.favicon_bitmaps WHERE icon_id IN (SELECT id FROM temp.target_icons)");
        db.Execute("DELETE FROM main.favicons WHERE id IN (SELECT id FROM temp.target_icons)");
        db.Execute("COMMIT");
        return matchingIds.Count;
    }
}
