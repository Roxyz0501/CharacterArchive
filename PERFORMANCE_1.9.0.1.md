# Character Archive 1.9.0.1 — local measurements

2026-12-12. Baseline: 1.9.0.0 (865f688c). Release .NET 10, Windows, ja-JP, tiered compilation disabled. The probe uses 64 synthetic characters with 42 jobs each. No player files, live game calls or network calls. Each cell is the median of five batches after up to 100 warm-up operations. Time: Stopwatch; allocations: GC.GetAllocatedBytesForCurrentThread. The test executable, not the plugin DLL, contains the probe.

| Operation | Iterations/batch | µs/op before → after | Allocated bytes/op before → after |
| --- | ---: | ---: | ---: |
| Store an existing character with a new last-seen time | 3000 | 3.165 → 0.232 | 8,472 → 0 |
| Same MSQ observation | 10000 | 0.068 → 0.021 | 152 → 0 |
| Update one playtime and refresh the list snapshot | 300 | 36.884 → 4.505 | 155,344 → 5,024 |
| Toggle the completed filter and check for a new snapshot | 300 | 32.301 → 0.012 | 155,256 → 0 |
| Format overview labels for all 64 unchanged rows | 500 | 27.806 → 0.552 | 28,672 → 0 |
| Reapply identical Lodestone ID without an image | 5000 | 0.045 → 0.020 | 88 → 0 |
| Export 64 mappings with flush and replacement | 8 | 1961.025 → 1521.700 | 187,832 → 18,064 |

The before run used the old Upsert, Snapshot, Revision and ExportToPath paths and equivalent overview formatting. The after run uses Capture (automatic lookup off), DisplaySnapshot, CharacterRevision, OverviewTextCache and ExportMapping. The capture input is prebuilt. Measurements exclude native player data acquisition, ImGui rendering, textures, and FPS. Cache hits exclude first-fill costs. Cold display copies each character and its jobs once; one changed character replaces one copy. A row of formatted labels is retained per displayed character, invalidated on a new record, language, culture or playtime mode. No new polling, background work or persistence schema.

Identical lookup results caused 25,100 → 0 dirty marks including warm-up, not disk writes. Unchanged quest observations read zero further completion flags. The offline fixture now checks the global storyline endpoint as well as the current expansion, rejects repeated flag reads, and permits the full story traversal only for the incomplete last expansion in this fixture. The quest calculation itself is unchanged.

The persistence probe coalesced 600 changes into one save (339 logical bytes). Existing failure/recovery, concurrent-save and lifecycle checks passed. These are not physical SSD byte counts. Both CSV runs produced identical 2,685-byte files (SHA-256 B97A28FF119BC0B83676F0E4973FE3C61C0EE9621387C64A6081365F6EE056AF). Export still flushes the temporary file to disk and replaces the destination; I/O latency varies. Added tests cover field quoting, order for duplicate names, isolation of stored jobs, stale lookup rejection, reformatting and invalidation. No live client test.

To rerun after a Release build (PowerShell):

```powershell
$env:DOTNET_TieredCompilation = '0'
dotnet run --project CharacterArchive.Tests -c Release --no-build -- --probe
```
