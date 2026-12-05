import {
  BookingStatus,
  type BookingStatusLike,
  type BookedTimeSlotResponse,
  type GetBookingResponse,
} from '../types/api';

export interface TimeSlotCell {
  fromIso: string;
  toIso: string;
  label: string;
  endLabel: string;
  status: 'free' | 'occupied' | 'past';
  occupiedByBookingId?: string;
}

export interface DayOption {
  dateKey: string; // YYYY-MM-DD in local time
  weekdayShort: string;
  dayNumber: string;
  monthShort: string;
  isToday: boolean;
}

export interface ValidationResult {
  valid: boolean;
  error?: string;
}

export interface CheckInDeadlineInfo {
  canCheckIn: boolean;
  isPastStart: boolean;
  minutesRemainingToDeadline: number;
  deadlineIso: string;
  urgency: 'normal' | 'warning' | 'overdue';
  label: string;
}

export function normalizeBookingStatus(status: BookingStatusLike): BookingStatus {
  if (typeof status === 'number') {
    if (status >= 0 && status <= 3) return status as BookingStatus;
    return BookingStatus.Pending;
  }
  switch (status) {
    case 'Confirmed':
      return BookingStatus.Confirmed;
    case 'Cancelled':
      return BookingStatus.Cancelled;
    case 'AutoCancelled':
      return BookingStatus.AutoCancelled;
    case 'Pending':
    default:
      return BookingStatus.Pending;
  }
}

export function getBookingStatusMeta(status: BookingStatusLike): {
  label: string;
  textColor: string;
  bgTint: string;
  borderColor: string;
} {
  const normalized = normalizeBookingStatus(status);
  switch (normalized) {
    case BookingStatus.Confirmed:
      return {
        label: 'Подтверждена',
        textColor: 'text-emerald-700',
        bgTint: 'bg-emerald-50',
        borderColor: 'border-emerald-200',
      };
    case BookingStatus.Cancelled:
      return {
        label: 'Отменена',
        textColor: 'text-slate-600',
        bgTint: 'bg-slate-100',
        borderColor: 'border-slate-200',
      };
    case BookingStatus.AutoCancelled:
      return {
        label: 'Автоотмена',
        textColor: 'text-rose-700',
        bgTint: 'bg-rose-50',
        borderColor: 'border-rose-200',
      };
    case BookingStatus.Pending:
    default:
      return {
        label: 'Ожидает подтверждения',
        textColor: 'text-amber-700',
        bgTint: 'bg-amber-50',
        borderColor: 'border-amber-200',
      };
  }
}

/**
 * Mirrors backend overlap predicate: b.From < to && b.To > from
 */
export function isTimeRangeOverlapping(
  aFromMs: number,
  aToMs: number,
  bFromMs: number,
  bToMs: number
): boolean {
  return aFromMs < bToMs && aToMs > bFromMs;
}

export function toLocalDateKey(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

export function parseLocalDateKey(dateKey: string): Date {
  const [y, m, d] = dateKey.split('-').map(Number);
  return new Date(y, (m || 1) - 1, d || 1, 0, 0, 0, 0);
}

const WEEKDAYS_RU = ['Вс', 'Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб'];
const MONTHS_RU = ['янв', 'фев', 'мар', 'апр', 'май', 'июн', 'июл', 'авг', 'сен', 'окт', 'ноя', 'дек'];

export function getNextDays(now: Date = new Date(), count: number = 7): DayOption[] {
  const days: DayOption[] = [];
  const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate());

  for (let i = 0; i < count; i++) {
    const d = new Date(startOfToday);
    d.setDate(startOfToday.getDate() + i);
    days.push({
      dateKey: toLocalDateKey(d),
      weekdayShort: WEEKDAYS_RU[d.getDay()],
      dayNumber: String(d.getDate()),
      monthShort: MONTHS_RU[d.getMonth()],
      isToday: i === 0,
    });
  }

  return days;
}

export function generateDaySlots(
  dateKey: string,
  bookedSlots: BookedTimeSlotResponse[],
  now: Date = new Date(),
  startHour: number = 8,
  endHour: number = 22,
  stepMinutes: number = 60
): TimeSlotCell[] {
  const baseDate = parseLocalDateKey(dateKey);
  const nowMs = now.getTime();
  const parsedBooked = bookedSlots.map((slot) => ({
    bookingId: slot.bookingId,
    fromMs: new Date(slot.from).getTime(),
    toMs: new Date(slot.to).getTime(),
  }));

  const cells: TimeSlotCell[] = [];
  const totalMinutesStart = startHour * 60;
  const totalMinutesEnd = endHour * 60;

  for (let min = totalMinutesStart; min < totalMinutesEnd; min += stepMinutes) {
    const slotStart = new Date(baseDate);
    slotStart.setHours(Math.floor(min / 60), min % 60, 0, 0);

    const slotEnd = new Date(baseDate);
    const endMin = min + stepMinutes;
    slotEnd.setHours(Math.floor(endMin / 60), endMin % 60, 0, 0);

    const fromMs = slotStart.getTime();
    const toMs = slotEnd.getTime();

    const conflict = parsedBooked.find((b) =>
      isTimeRangeOverlapping(fromMs, toMs, b.fromMs, b.toMs)
    );

    let status: TimeSlotCell['status'] = 'free';
    if (conflict) {
      status = 'occupied';
    } else if (fromMs < nowMs) {
      status = 'past';
    }

    cells.push({
      fromIso: slotStart.toISOString(),
      toIso: slotEnd.toISOString(),
      label: formatTimeHHMM(slotStart),
      endLabel: formatTimeHHMM(slotEnd),
      status,
      occupiedByBookingId: conflict?.bookingId,
    });
  }

  return cells;
}

export function validateBookingRange(
  fromIso: string,
  toIso: string,
  bookedSlots: BookedTimeSlotResponse[],
  now: Date = new Date()
): ValidationResult {
  const fromDate = new Date(fromIso);
  const toDate = new Date(toIso);

  if (Number.isNaN(fromDate.getTime()) || Number.isNaN(toDate.getTime())) {
    return { valid: false, error: 'Укажите корректные дату и время начала и окончания.' };
  }

  const fromMs = fromDate.getTime();
  const toMs = toDate.getTime();

  if (fromMs >= toMs) {
    return { valid: false, error: 'Время начала должно быть раньше времени окончания.' };
  }

  if (fromMs < now.getTime()) {
    return { valid: false, error: 'Нельзя создать бронирование в прошлом.' };
  }

  const conflict = bookedSlots.find((slot) =>
    isTimeRangeOverlapping(fromMs, toMs, new Date(slot.from).getTime(), new Date(slot.to).getTime())
  );

  if (conflict) {
    return {
      valid: false,
      error: `Выбранный интервал пересекается с существующей бронью (${formatSlotRange(conflict.from, conflict.to)}).`,
    };
  }

  return { valid: true };
}

export function formatTimeHHMM(dateInput: Date | string): string {
  const d = typeof dateInput === 'string' ? new Date(dateInput) : dateInput;
  if (Number.isNaN(d.getTime())) return '--:--';
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}

export function formatSlotRange(fromIso: string, toIso: string): string {
  return `${formatTimeHHMM(fromIso)} — ${formatTimeHHMM(toIso)}`;
}

export function formatDateTimeRu(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const day = String(d.getDate()).padStart(2, '0');
  const month = MONTHS_RU[d.getMonth()];
  const year = d.getFullYear();
  return `${day} ${month} ${year}, ${formatTimeHHMM(d)}`;
}

export function formatShortDateRu(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return `${String(d.getDate()).padStart(2, '0')} ${MONTHS_RU[d.getMonth()]}`;
}

export function getCheckInDeadlineInfo(
  booking: Pick<GetBookingResponse, 'from' | 'status'>,
  now: Date = new Date(),
  expirationMinutes: number = 15
): CheckInDeadlineInfo {
  const normalized = normalizeBookingStatus(booking.status);
  const fromMs = new Date(booking.from).getTime();
  const deadlineMs = fromMs + expirationMinutes * 60_000;
  const nowMs = now.getTime();
  const minutesRemaining = Math.ceil((deadlineMs - nowMs) / 60_000);
  const isPastStart = nowMs >= fromMs;

  if (normalized !== BookingStatus.Pending) {
    return {
      canCheckIn: false,
      isPastStart,
      minutesRemainingToDeadline: minutesRemaining,
      deadlineIso: new Date(deadlineMs).toISOString(),
      urgency: 'normal',
      label: getBookingStatusMeta(normalized).label,
    };
  }

  if (minutesRemaining <= 0) {
    return {
      canCheckIn: true,
      isPastStart: true,
      minutesRemainingToDeadline: 0,
      deadlineIso: new Date(deadlineMs).toISOString(),
      urgency: 'overdue',
      label: 'Время подтверждения истекло',
    };
  }

  if (isPastStart) {
    return {
      canCheckIn: true,
      isPastStart: true,
      minutesRemainingToDeadline: minutesRemaining,
      deadlineIso: new Date(deadlineMs).toISOString(),
      urgency: 'warning',
      label: `Подтвердите в течение ${minutesRemaining} мин`,
    };
  }

  return {
    canCheckIn: true,
    isPastStart: false,
    minutesRemainingToDeadline: minutesRemaining,
    deadlineIso: new Date(deadlineMs).toISOString(),
    urgency: 'normal',
    label: `Подтвердить до ${formatTimeHHMM(new Date(deadlineMs))}`,
  };
}

export function parseJwtSub(token: string): string | null {
  try {
    const parts = token.split('.');
    if (parts.length < 2) return null;
    const base64Url = parts[1];
    const base64 = base64Url.replace(/-/g, '+').replace(/_/g, '/');
    const padded = base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), '=');
    const decoded =
      typeof atob === 'function'
        ? atob(padded)
        : Buffer.from(padded, 'base64').toString('utf8');
    const payload = JSON.parse(decoded) as Record<string, unknown>;
    return typeof payload.sub === 'string' ? payload.sub : null;
  } catch {
    return null;
  }
}

export function toLocalDateTimeInputValue(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  const hh = String(d.getHours()).padStart(2, '0');
  const mm = String(d.getMinutes()).padStart(2, '0');
  return `${y}-${m}-${day}T${hh}:${mm}`;
}
