-- Upgrade booking states for the booking-only flow. Re-runnable; no records are deleted.
-- Run after stopping the previous application version.
BEGIN;
ALTER TABLE bookings ADD COLUMN IF NOT EXISTS reserved_seats integer;
ALTER TABLE bookings ADD COLUMN IF NOT EXISTS seats_released boolean NOT NULL DEFAULT false;

DO $$
DECLARE constraint_name text;
BEGIN
    FOR constraint_name IN
        SELECT conname FROM pg_constraint
        WHERE conrelid = 'bookings'::regclass AND contype = 'c'
          AND pg_get_constraintdef(oid) LIKE '%booking_status%'
    LOOP
        EXECUTE format('ALTER TABLE bookings DROP CONSTRAINT %I', constraint_name);
    END LOOP;
END $$;

-- Preserve cancelled/released bookings; never reserve their seats again.
UPDATE bookings SET booking_status = CASE
    WHEN booking_status IN ('CANCELLED', 'EXPIRED') OR seats_released THEN 'CANCELLED'
    ELSE 'CONFIRMED'
END
WHERE booking_status IN ('PENDING_CONFIRMATION', 'PENDING_PAYMENT', 'PAID', 'CANCELLED', 'EXPIRED', 'CONFIRMED');
ALTER TABLE bookings ALTER COLUMN booking_status SET DEFAULT 'CONFIRMED';
ALTER TABLE bookings ADD CONSTRAINT bookings_booking_status_check
    CHECK (booking_status IN ('CONFIRMED', 'CANCELLED'));
COMMIT;
