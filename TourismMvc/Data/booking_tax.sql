-- Add tax snapshots for new bookings. Historical amounts remain unchanged.
-- Existing bookings and legacy writers retain a zero tax rate by default.
BEGIN;
ALTER TABLE bookings
    ADD COLUMN IF NOT EXISTS tax_rate numeric(5,4) NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS tax_amount numeric(19,0) NOT NULL DEFAULT 0;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'bookings'::regclass AND conname = 'bookings_tax_rate_check') THEN
        ALTER TABLE bookings ADD CONSTRAINT bookings_tax_rate_check CHECK (tax_rate >= 0 AND tax_rate <= 1);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'bookings'::regclass AND conname = 'bookings_tax_amount_check') THEN
        ALTER TABLE bookings ADD CONSTRAINT bookings_tax_amount_check CHECK (tax_amount >= 0);
    END IF;
END $$;
COMMIT;
