# Observed iOS local activity format

This is an empirical description, not an official adidas specification. One copied iOS Documents export was inspected. No real workout coordinates, user IDs, device IDs or tokens are included in this repository.

```text
Documents/
  RTSportActivities/
    sport-activities-<account>.sqlite
    sport-activities-<account>.sqlite-wal   (if present)
    sport-activities-<account>.sqlite-shm   (if present)
  RTSportActivitiesTraceData/
    <activity-uuid>/traces/gps.bin
```

The `SportActivity` table includes `id`, `startTime`, `duration`, `sportType`, `trackMetricsFeature`, `deletedAt`, `serverDeletedAt`, and `invalid`. `startTime` is Unix milliseconds; `duration` is milliseconds. `trackMetricsFeature` is JSON and its `distance` is meters. The trace directory is keyed by the activity UUID.

## GPS binary

All decoded fields are big-endian. The file begins with a 4-byte unsigned record count, followed by exactly that many 38-byte records. The expected length is `4 + count * 38`.

| Record offset | Size | Type | Meaning |
|---:|---:|---|---|
| 0 | 8 | signed int64 | Unix timestamp (milliseconds) |
| 8 | 4 | IEEE 754 float32 | longitude (degrees) |
| 12 | 4 | IEEE 754 float32 | latitude (degrees) |
| 16 | 4 | IEEE 754 float32 | elevation (meters) |
| 20 | 18 | not interpreted | other fields; ignored |

The GPX writer preserves decoded values and UTC millisecond timestamps in one track segment. No interpolation, smoothing, timestamp fabrication or pause inference is performed. The parser rejects invalid lengths, non-finite coordinates, out-of-range coordinates and decreasing timestamps. It requires at least two points. Format variants may need a new decoder rather than guessing offsets.
