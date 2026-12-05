import test from 'node:test';
import assert from 'node:assert/strict';
import { BookingStatus } from '../types/api';
import {
  generateDaySlots,
  getBookingStatusMeta,
  getCheckInDeadlineInfo,
  getNextDays,
  isTimeRangeOverlapping,
  normalizeBookingStatus,
  parseJwtSub,
  toLocalDateKey,
  validateBookingRange,
} from './bookingLogic';

test('isTimeRangeOverlapping matches backend half-open interval semantics', () => {
  const t10 = Date.UTC(2026, 10, 24, 10, 0);
  const t11 = Date.UTC(2026, 10, 24, 11, 0);
  const t12 = Date.UTC(2026, 10, 24, 12, 0);

  // Adjacent intervals [10:00, 11:00) and [11:00, 12:00) must NOT overlap
  assert.equal(isTimeRangeOverlapping(t10, t11, t11, t12), false);

  // Overlapping intervals [10:00, 11:30) and [11:00, 12:00) MUST overlap
  const t1130 = Date.UTC(2026, 10, 24, 11, 30);
  assert.equal(isTimeRangeOverlapping(t10, t1130, t11, t12), true);
});

test('generateDaySlots marks past, occupied, and free slots accurately', () => {
  const now = new Date(2026, 10, 24, 10, 30, 0, 0);
  const dateKey = toLocalDateKey(now);

  const slot11Start = new Date(2026, 10, 24, 11, 0, 0, 0).toISOString();
  const slot12End = new Date(2026, 10, 24, 12, 0, 0, 0).toISOString();

  const slots = generateDaySlots(
    dateKey,
    [{ bookingId: 'b-1', from: slot11Start, to: slot12End }],
    now,
    9,
    13,
    60
  );

  assert.equal(slots.length, 4);
  assert.equal(slots[0].label, '09:00');
  assert.equal(slots[0].status, 'past');
  assert.equal(slots[1].label, '10:00');
  assert.equal(slots[1].status, 'past');
  assert.equal(slots[2].label, '11:00');
  assert.equal(slots[2].status, 'occupied');
  assert.equal(slots[2].occupiedByBookingId, 'b-1');
  assert.equal(slots[3].label, '12:00');
  assert.equal(slots[3].status, 'free');
});

test('validateBookingRange rejects past times, inverted ranges, and overlapping slots', () => {
  const now = new Date(2026, 10, 24, 10, 0, 0, 0);
  const futureFrom = new Date(2026, 10, 24, 12, 0, 0, 0).toISOString();
  const futureTo = new Date(2026, 10, 24, 13, 0, 0, 0).toISOString();
  const pastFrom = new Date(2026, 10, 24, 9, 0, 0, 0).toISOString();

  assert.equal(validateBookingRange(futureTo, futureFrom, [], now).valid, false);
  assert.equal(validateBookingRange(pastFrom, futureTo, [], now).valid, false);

  const booked = [{ bookingId: 'b-1', from: futureFrom, to: futureTo }];
  assert.equal(
    validateBookingRange(
      new Date(2026, 10, 24, 12, 30, 0, 0).toISOString(),
      new Date(2026, 10, 24, 13, 30, 0, 0).toISOString(),
      booked,
      now
    ).valid,
    false
  );

  // Adjacent after 13:00 is valid
  assert.equal(
    validateBookingRange(
      futureTo,
      new Date(2026, 10, 24, 14, 0, 0, 0).toISOString(),
      booked,
      now
    ).valid,
    true
  );
});

test('normalizeBookingStatus handles both numeric enum values and string names', () => {
  assert.equal(normalizeBookingStatus(0), BookingStatus.Pending);
  assert.equal(normalizeBookingStatus(1), BookingStatus.Confirmed);
  assert.equal(normalizeBookingStatus('AutoCancelled'), BookingStatus.AutoCancelled);
  assert.equal(getBookingStatusMeta(3).label, 'Автоотмена');
});

test('getCheckInDeadlineInfo computes warning and overdue windows for 15m worker expiration', () => {
  const start = new Date(2026, 10, 24, 14, 0, 0, 0);
  const booking = { from: start.toISOString(), status: BookingStatus.Pending };

  // 10 mins after start -> 5 mins remaining -> warning
  const at1410 = new Date(2026, 10, 24, 14, 10, 0, 0);
  const infoWarning = getCheckInDeadlineInfo(booking, at1410, 15);
  assert.equal(infoWarning.urgency, 'warning');
  assert.equal(infoWarning.minutesRemainingToDeadline, 5);

  // 16 mins after start -> overdue
  const at1416 = new Date(2026, 10, 24, 14, 16, 0, 0);
  const infoOverdue = getCheckInDeadlineInfo(booking, at1416, 15);
  assert.equal(infoOverdue.urgency, 'overdue');
  assert.equal(infoOverdue.minutesRemainingToDeadline, 0);
});

test('getNextDays returns 7 consecutive days starting today', () => {
  const now = new Date(2026, 10, 23, 12, 0, 0, 0);
  const days = getNextDays(now, 7);
  assert.equal(days.length, 7);
  assert.equal(days[0].isToday, true);
  assert.equal(days[0].dateKey, '2026-11-23');
  assert.equal(days[6].dateKey, '2026-11-29');
});

test('parseJwtSub extracts sub claim from JWT', () => {
  const payload = Buffer.from(JSON.stringify({ sub: 'user-1234', exp: 9999999999 })).toString('base64url');
  const fakeJwt = `header.${payload}.sig`;
  assert.equal(parseJwtSub(fakeJwt), 'user-1234');
  assert.equal(parseJwtSub('invalid-token'), null);
});
