import { AlertCircle, Bell, BellOff, Calendar, CheckCircle2, Clock, Info, RefreshCw } from 'lucide-react';
import { useEffect, useMemo, useState, type FormEvent } from 'react';
import type { GetBookingResponse, GetResourceResponse } from '../types/api';
import {
  formatDateTimeRu,
  formatSlotRange,
  generateDaySlots,
  getBookingStatusMeta,
  getNextDays,
  toLocalDateKey,
  toLocalDateTimeInputValue,
  validateBookingRange,
  type TimeSlotCell,
} from '../utils/bookingLogic';

interface SlotBookingPanelProps {
  resource: GetResourceResponse | null;
  loadingResource: boolean;
  isSubscribed: boolean;
  selectedDateKey: string;
  onSelectDateKey: (dateKey: string) => void;
  onToggleSubscription: (resourceId: string) => void;
  onRefreshResource: (resourceId: string) => void;
  onCreateBooking: (resourceId: string, fromIso: string, toIso: string) => Promise<string>;
  onInspectBooking: (bookingId: string) => Promise<GetBookingResponse>;
  onOpenCabinet: () => void;
}

export function SlotBookingPanel({
  resource,
  loadingResource,
  isSubscribed,
  selectedDateKey,
  onSelectDateKey,
  onToggleSubscription,
  onRefreshResource,
  onCreateBooking,
  onInspectBooking,
  onOpenCabinet,
}: SlotBookingPanelProps) {
  const [stepMinutes, setStepMinutes] = useState<30 | 60>(60);
  const [selectedSlot, setSelectedSlot] = useState<TimeSlotCell | null>(null);
  const [customFrom, setCustomFrom] = useState('');
  const [customTo, setCustomTo] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [createdBookingId, setCreatedBookingId] = useState<string | null>(null);
  const [inspectedBooking, setInspectedBooking] = useState<GetBookingResponse | null>(null);
  const [inspectLoading, setInspectLoading] = useState(false);

  const days = useMemo(() => getNextDays(new Date(), 7), []);

  const daySlots = useMemo(() => {
    if (!resource) return [];
    return generateDaySlots(
      selectedDateKey,
      resource.bookedSlots ?? [],
      new Date(),
      8,
      22,
      stepMinutes
    );
  }, [resource, selectedDateKey, stepMinutes]);

  // Reset slot selection when resource or date changes
  useEffect(() => {
    setSelectedSlot(null);
    setSubmitError(null);
    setInspectedBooking(null);

    // Pre-fill custom inputs with the first free slot on that day
    const firstFree = daySlots.find((s) => s.status === 'free');
    if (firstFree) {
      setCustomFrom(toLocalDateTimeInputValue(firstFree.fromIso));
      setCustomTo(toLocalDateTimeInputValue(firstFree.toIso));
    } else {
      const d = selectedDateKey;
      setCustomFrom(`${d}T10:00`);
      setCustomTo(`${d}T11:00`);
    }
  }, [resource?.id, selectedDateKey, stepMinutes]);

  const handlePickSlot = (slot: TimeSlotCell) => {
    setSubmitError(null);
    setCreatedBookingId(null);
    if (slot.status === 'occupied' && slot.occupiedByBookingId) {
      setInspectLoading(true);
      onInspectBooking(slot.occupiedByBookingId)
        .then((res) => setInspectedBooking(res))
        .catch(() => setInspectedBooking(null))
        .finally(() => setInspectLoading(false));
      return;
    }
    if (slot.status !== 'free') return;
    setSelectedSlot(slot);
    setCustomFrom(toLocalDateTimeInputValue(slot.fromIso));
    setCustomTo(toLocalDateTimeInputValue(slot.toIso));
  };

  const handleSubmitBooking = async (e: FormEvent) => {
    e.preventDefault();
    if (!resource) return;
    setSubmitError(null);
    setCreatedBookingId(null);

    const fromDate = new Date(customFrom);
    const toDate = new Date(customTo);
    const fromIso = Number.isNaN(fromDate.getTime()) ? '' : fromDate.toISOString();
    const toIso = Number.isNaN(toDate.getTime()) ? '' : toDate.toISOString();

    const check = validateBookingRange(fromIso, toIso, resource.bookedSlots ?? [], new Date());
    if (!check.valid) {
      setSubmitError(check.error || 'Некорректный временной интервал.');
      return;
    }

    setSubmitting(true);
    try {
      const bookingId = await onCreateBooking(resource.id, fromIso, toIso);
      setCreatedBookingId(bookingId);
      setSelectedSlot(null);
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'Ошибка при создании бронирования.');
    } finally {
      setSubmitting(false);
    }
  };

  if (!resource) {
    return (
      <section className="bg-white border border-slate-200 rounded-xl p-10 text-center">
        <Calendar className="w-8 h-8 text-slate-400 mx-auto" aria-hidden="true" />
        <h2 className="mt-3 text-lg font-semibold text-slate-900">Выберите ресурс для бронирования</h2>
        <p className="mt-1.5 text-sm text-slate-600 max-w-md mx-auto">
          Откройте любую переговорную комнату или оборудование из списка слева, чтобы посмотреть доступные временные слоты и оформить бронь.
        </p>
      </section>
    );
  }

  const slotsForSelectedDay = (resource.bookedSlots ?? []).filter(
    (s) => toLocalDateKey(new Date(s.from)) === selectedDateKey
  );

  return (
    <section
      aria-label={`Расписание ресурса ${resource.name}`}
      className="bg-white border border-slate-200 rounded-xl divide-y divide-slate-200"
    >
      {/* Header */}
      <div className="p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div className="min-w-0">
          <p className="text-xs text-slate-500 tabular-nums">
            Занятых слотов на неделю: {resource.bookedSlots?.length ?? 0}
          </p>
          <h1 className="mt-1 text-xl sm:text-2xl font-bold tracking-tight text-slate-900 truncate">
            {resource.name}
          </h1>
        </div>

        <div className="flex items-center gap-2 shrink-0">
          <button
            type="button"
            onClick={() => onToggleSubscription(resource.id)}
            className={`inline-flex items-center gap-1.5 px-3 py-2 text-xs font-medium rounded-lg border transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
              isSubscribed
                ? 'bg-blue-50 text-blue-800 border-blue-200 hover:bg-blue-100'
                : 'bg-white text-slate-700 border-slate-200 hover:bg-slate-50'
            }`}
          >
            {isSubscribed ? (
              <>
                <Bell className="w-3.5 h-3.5" aria-hidden="true" />
                <span>Уведомления включены</span>
              </>
            ) : (
              <>
                <BellOff className="w-3.5 h-3.5" aria-hidden="true" />
                <span>Подписаться на слоты</span>
              </>
            )}
          </button>

          <button
            type="button"
            onClick={() => onRefreshResource(resource.id)}
            disabled={loadingResource}
            aria-label="Обновить расписание ресурса"
            className="inline-flex items-center justify-center w-9 h-9 text-slate-600 hover:text-slate-900 bg-white border border-slate-200 hover:bg-slate-50 rounded-lg cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-4 h-4 ${loadingResource ? 'animate-spin' : ''}`} aria-hidden="true" />
          </button>
        </div>
      </div>

      {/* 7-day Date Picker Strip */}
      <div className="p-6 space-y-4">
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div>
            <h2 className="text-sm font-semibold text-slate-900">1. Выберите дату</h2>
            <p className="text-xs text-slate-500">
              Доступно расписание занятости на ближайшие 7 дней
            </p>
          </div>

          <div className="inline-flex items-center p-1 bg-slate-100 rounded-lg self-start">
            <button
              type="button"
              onClick={() => setStepMinutes(60)}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors cursor-pointer whitespace-nowrap ${
                stepMinutes === 60
                  ? 'bg-white text-slate-900 shadow-xs'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Шаг 60 мин
            </button>
            <button
              type="button"
              onClick={() => setStepMinutes(30)}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors cursor-pointer whitespace-nowrap ${
                stepMinutes === 30
                  ? 'bg-white text-slate-900 shadow-xs'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              Шаг 30 мин
            </button>
          </div>
        </div>

        <div className="grid grid-cols-7 gap-2" role="tablist" aria-label="Выбор даты">
          {days.map((day) => {
            const active = day.dateKey === selectedDateKey;
            const dayBusyCount = (resource.bookedSlots ?? []).filter(
              (s) => toLocalDateKey(new Date(s.from)) === day.dateKey
            ).length;

            return (
              <button
                key={day.dateKey}
                type="button"
                role="tab"
                aria-selected={active}
                onClick={() => onSelectDateKey(day.dateKey)}
                className={`p-2.5 rounded-lg border text-center transition-colors cursor-pointer ${
                  active
                    ? 'bg-slate-900 text-white border-slate-900'
                    : 'bg-white text-slate-700 border-slate-200 hover:bg-slate-50'
                }`}
              >
                <p className={`text-[11px] font-medium ${active ? 'text-slate-300' : 'text-slate-500'}`}>
                  {day.isToday ? 'Сегодня' : day.weekdayShort}
                </p>
                <p className="mt-0.5 text-base font-bold tabular-nums">{day.dayNumber}</p>
                <p className={`text-[11px] ${active ? 'text-slate-300' : 'text-slate-500'}`}>
                  {day.monthShort}
                </p>
                {dayBusyCount > 0 && (
                  <p
                    className={`mt-1 text-[10px] font-mono tabular-nums ${
                      active ? 'text-amber-300' : 'text-amber-700'
                    }`}
                  >
                    {dayBusyCount} брон.
                  </p>
                )}
              </button>
            );
          })}
        </div>
      </div>

      {/* Time Slot Grid */}
      <div className="p-6 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-sm font-semibold text-slate-900">2. Выберите временной слот</h2>
          <div className="flex items-center gap-4 text-xs text-slate-500">
            <span>Свободно — доступно для клика</span>
            <span aria-hidden="true">·</span>
            <span>Занято — нажмите для просмотра</span>
          </div>
        </div>

        <div className="grid grid-cols-2 sm:grid-cols-4 md:grid-cols-5 lg:grid-cols-7 gap-2">
          {daySlots.map((slot) => {
            const isSelected = selectedSlot?.fromIso === slot.fromIso;
            const isFree = slot.status === 'free';
            const isOccupied = slot.status === 'occupied';
            const isPast = slot.status === 'past';

            return (
              <button
                key={slot.fromIso}
                type="button"
                disabled={isPast}
                onClick={() => handlePickSlot(slot)}
                aria-label={`Слот ${slot.label}–${slot.endLabel}, ${
                  isFree ? 'свободен' : isOccupied ? 'занят' : 'прошёл'
                }`}
                className={`px-2.5 py-2.5 rounded-lg border text-left transition-colors tabular-nums ${
                  isSelected
                    ? 'bg-blue-700 text-white border-blue-700 cursor-pointer'
                    : isFree
                    ? 'bg-white text-slate-900 border-slate-200 hover:border-blue-500 hover:bg-blue-50/40 cursor-pointer'
                    : isOccupied
                    ? 'bg-amber-50/70 text-amber-900 border-amber-200 hover:bg-amber-100/70 cursor-pointer'
                    : 'bg-slate-50 text-slate-400 border-slate-100 cursor-not-allowed'
                }`}
              >
                <p className="text-xs font-mono font-semibold">
                  {slot.label}
                </p>
                <p
                  className={`mt-0.5 text-[11px] ${
                    isSelected
                      ? 'text-blue-100'
                      : isOccupied
                      ? 'text-amber-700 font-medium'
                      : isPast
                      ? 'text-slate-400'
                      : 'text-slate-500'
                  }`}
                >
                  {isOccupied ? 'Занято' : isPast ? 'Прошло' : `до ${slot.endLabel}`}
                </p>
              </button>
            );
          })}
        </div>

        {/* Inspect Occupied Booking Card */}
        {(inspectLoading || inspectedBooking) && (
          <div className="p-4 bg-slate-50 border border-slate-200 rounded-lg">
            {inspectLoading ? (
              <p className="text-xs text-slate-600">Загрузка сведений о бронировании…</p>
            ) : inspectedBooking ? (
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                <div>
                  <p className="text-sm font-medium text-slate-900 tabular-nums">
                    Слот занят: {formatDateTimeRu(inspectedBooking.from)} —{' '}
                    {formatSlotRange(inspectedBooking.from, inspectedBooking.to).split('—')[1]}
                  </p>
                  <p className="mt-0.5 text-xs text-slate-600">
                    Статус: <span className="font-semibold">{getBookingStatusMeta(inspectedBooking.status).label}</span>
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() => setInspectedBooking(null)}
                  className="text-xs font-medium text-slate-600 hover:text-slate-900 self-start sm:self-center cursor-pointer"
                >
                  Скрыть
                </button>
              </div>
            ) : null}
          </div>
        )}
      </div>

      {/* Booking Form */}
      <div className="p-6 bg-slate-50/50">
        <h2 className="text-sm font-semibold text-slate-900">
          3. Оформить бронирование
        </h2>
        <p className="mt-1 text-xs text-slate-600">
          После создания брони необходимо подтвердить присутствие в течение 15 минут с момента начала слота.
        </p>

        <form onSubmit={handleSubmitBooking} className="mt-4 grid grid-cols-1 sm:grid-cols-12 gap-4 items-end">
          <div className="sm:col-span-4">
            <label htmlFor="booking-from-input" className="block text-xs font-medium text-slate-700">
              Начало
            </label>
            <input
              id="booking-from-input"
              type="datetime-local"
              value={customFrom}
              onChange={(e) => setCustomFrom(e.target.value)}
              className="mt-1 w-full px-3 py-2 text-sm font-mono bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600"
            />
          </div>

          <div className="sm:col-span-4">
            <label htmlFor="booking-to-input" className="block text-xs font-medium text-slate-700">
              Окончание
            </label>
            <input
              id="booking-to-input"
              type="datetime-local"
              value={customTo}
              onChange={(e) => setCustomTo(e.target.value)}
              className="mt-1 w-full px-3 py-2 text-sm font-mono bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600"
            />
          </div>

          <div className="sm:col-span-4">
            <button
              type="submit"
              disabled={submitting}
              className="w-full inline-flex items-center justify-center gap-2 px-4 py-2.5 text-sm font-medium text-white bg-blue-700 hover:bg-blue-800 disabled:opacity-60 rounded-lg transition-colors cursor-pointer"
            >
              <Clock className="w-4 h-4" aria-hidden="true" />
              <span>{submitting ? 'Бронирование...' : 'Забронировать слот'}</span>
            </button>
          </div>
        </form>

        {submitError && (
          <div
            role="alert"
            className="mt-4 flex items-start gap-2 p-3 text-sm text-rose-800 bg-rose-50 border border-rose-200 rounded-lg"
          >
            <AlertCircle className="w-4 h-4 mt-0.5 shrink-0" aria-hidden="true" />
            <span>{submitError}</span>
          </div>
        )}

        {createdBookingId && (
          <div
            role="status"
            className="mt-4 flex flex-col sm:flex-row sm:items-center justify-between gap-3 p-3.5 text-sm text-emerald-900 bg-emerald-50 border border-emerald-200 rounded-lg"
          >
            <div className="flex items-start gap-2">
              <CheckCircle2 className="w-4 h-4 mt-0.5 text-emerald-700 shrink-0" aria-hidden="true" />
              <div>
                <p className="font-medium">Бронирование успешно создано</p>
                <p className="text-xs font-mono text-emerald-800 mt-0.5">Номер брони: {createdBookingId}</p>
              </div>
            </div>
            <button
              type="button"
              onClick={onOpenCabinet}
              className="px-3 py-1.5 text-xs font-medium text-emerald-900 bg-white border border-emerald-300 hover:bg-emerald-100 rounded-md whitespace-nowrap shrink-0 cursor-pointer"
            >
              Открыть в личном кабинете
            </button>
          </div>
        )}

        {/* Day's Occupied Summary */}
        {slotsForSelectedDay.length > 0 && (
          <div className="mt-5 pt-4 border-t border-slate-200">
            <p className="text-xs font-medium text-slate-600 flex items-center gap-1.5">
              <Info className="w-3.5 h-3.5 text-slate-400" aria-hidden="true" />
              <span>Занятые интервалы на выбранную дату ({slotsForSelectedDay.length}):</span>
            </p>
            <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs font-mono text-slate-700 tabular-nums">
              {slotsForSelectedDay.map((s) => (
                <span key={s.bookingId}>
                  {formatSlotRange(s.from, s.to)}
                </span>
              ))}
            </div>
          </div>
        )}
      </div>
    </section>
  );
}
