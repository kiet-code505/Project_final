# Booking flow checks

Submitting `/order-booking` creates a `CONFIRMED` booking and reserves its seats in one transaction. There is no second checkout, expiry countdown, gateway callback or background reconciliation. Confirmation stays private to the owner or the guest's receipt cookie. Admin can cancel a future booking, releasing reserved seats exactly once.

Apply `TourismMvc/Data/booking_confirmed.sql` before running the new version against an existing database. Stop the old application first. This re-runnable transaction converts active historical states to `CONFIRMED`, keeps cancelled/expired/released reservations cancelled, and updates the status constraint. It does not delete records, historical transaction tables or old policy column values. Those historical columns/tables are no longer mapped by the application.

From the repository root:

```powershell
dotnet build artifacts/booking-only/BookingOnlyCheck.csproj -o artifacts/booking-only/test-build
dotnet artifacts/booking-only/test-build/BookingOnlyCheck.dll
```

Checks use the configured PostgreSQL connection but create a uniquely named, isolated schema. They do not seed or edit the application's tables. The isolated schema is removed in `finally`. Tests cover direct booking completion, authoritative prices, passenger validation, guest/owner privacy, repeat submission, concurrent last-seat reservations, admin cancellation, EN/VI labels and removed endpoints.

To apply the upgrade to the configured application database, use `--upgrade`. This saves a snapshot of booking IDs, statuses and seat reservation flags in this directory before executing the SQL transaction.

`--serve` runs the isolated preview on port 5056. POST `/__fixture/stop` shuts it down and removes the isolated schema. This endpoint exists only in the test host. Previous gateway fixtures under `artifacts/` document the retired feature; use this test suite for the current booking flow.

Tax upgrade: stop the app, then run the test executable with --upgrade-tax to apply TourismMvc/Data/booking_tax.sql. Historical amounts stay unchanged. New bookings store 5% tax, rounded once to whole dong. Tests cover stored tax, tampered client amounts, receipts, initial totals, rounding and repeatable legacy schema upgrades.
