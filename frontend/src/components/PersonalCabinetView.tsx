import { AlertCircle, CheckCircle2, Clock, LogOut, RefreshCw, Search, Trash2, XCircle } from 'lucide-react';
import { useMemo, useState, type FormEvent } from 'react';
import {
  BookingStatus,
  type GetBookingResponse,
  type GetResourceResponse,
  type UserMeResponse,
} from '../types/api';
import {
  formatDateTimeRu,
  formatTimeHHMM,
  getBookingStatusMeta,
  getCheckInDeadlineInfo,
  normalizeBookingStatus,
} from '../utils/bookingLogic';

type StatusFilter = 'all' | 'pending' | 'confirmed' | 'cancelled';

interface PersonalCabinetViewProps {
  me: UserMeResponse | null;
  loading: boolean;
  error: string | null;
  resourcesById: Record<string, GetResourceResponse>;
  onRefresh: () => Promise<void>;
  onConfirmBooking: (bookingId: string) => Promise<void>;
  onCancelBooking: (bookingId: string) => Promise<void>;
  onLookupBooking: (bookingId: string) => Promise<GetBookingResponse>;
  onNavigateToResource: (resourceId: string, dateIso?: string) => void;
  onLogout: () => void;
}

export function PersonalCabinetView({
  me,
  loading,
  error,
  resourcesById,
  onRefresh,
  onConfirmBooking,
  onCancelBooking,
  onLookupBooking,
  onNavigateToResource,
  onLogout,
}: PersonalCabinetViewProps) {
  const [filter, setFilter] = useState<StatusFilter>('all');
  const [busyBookingId, setBusyBookingId] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [lookupId, setLookupId] = useState('');
  const [lookupResult, setLookupResult] = useState<GetBookingResponse | null>(null);
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [lookupLoading, setLookupLoading] = useState(false);

  const bookings = me?.bookings ?? [];

  const stats = useMemo(() => {
    let pending = 0;
    let confirmed = 0;
    let cancelled = 0;
    for (const b of bookings) {
      const st = normalizeBookingStatus(b.status);
      if (st === BookingStatus.Pending) pending++;
      else if (st === BookingStatus.Confirmed) confirmed++;
      else cancelled++;
    }
    return {
      total: bookings.length,
      pending,
      confirmed,
      cancelled,
    };
  }, [bookings]);

  const filteredBookings = useMemo(() => {
    return bookings.filter((b) => {
      const st = normalizeBookingStatus(b.status);
      if (filter === 'pending') return st === BookingStatus.Pending;
      if (filter === 'confirmed') return st === BookingStatus.Confirmed;
      if (filter === 'cancelled') {
        return st === BookingStatus.Cancelled || st === BookingStatus.AutoCancelled;
      }
      return true;
    });
  }, [bookings, filter]);

  const handleConfirm = async (id: string) => {
    setActionError(null);
    setBusyBookingId(id);
    try {
      await onConfirmBooking(id);
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Не удалось подтвердить бронь.');
    } finally {
      setBusyBookingId(null);
    }
  };

  const handleCancel = async (id: string) => {
    setActionError(null);
    setBusyBookingId(id);
    try {
      await onCancelBooking(id);
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Не удалось отменить бронь.');
    } finally {
      setBusyBookingId(null);
    }
  };

  const handleLookup = async (e: FormEvent) => {
    e.preventDefault();
    setLookupError(null);
    setLookupResult(null);
    if (!lookupId.trim()) {
      setLookupError('Введите UUID бронирования.');
      return;
    }
    setLookupLoading(true);
    try {
      const found = await onLookupBooking(lookupId.trim());
      setLookupResult(found);
    } catch (err) {
      setLookupError(err instanceof Error ? err.message : 'Бронирование не найдено.');
    } finally {
      setLookupLoading(false);
    }
  };

  return (
    <div className="space-y-6">
      {/* Profile & Session Header */}
      <section className="bg-white border border-slate-200 rounded-xl p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <p className="text-xs text-slate-500">
            Профиль пользователя
          </p>
          <h1 className="mt-1 text-2xl font-bold tracking-tight text-slate-900">
            Личный кабинет — {me?.username ?? 'Загрузка…'}
          </h1>
        </div>

        <div className="flex items-center gap-2.5 shrink-0">
          <button
            type="button"
            onClick={() => onRefresh()}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 text-xs font-medium text-slate-700 bg-white border border-slate-200 hover:bg-slate-50 rounded-lg whitespace-nowrap cursor-pointer disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} aria-hidden="true" />
            <span>Обновить</span>
          </button>

          <button
            type="button"
            onClick={onLogout}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 text-xs font-medium text-rose-700 bg-rose-50 border border-rose-200 hover:bg-rose-100 rounded-lg whitespace-nowrap cursor-pointer"
          >
            <LogOut className="w-3.5 h-3.5" aria-hidden="true" />
            <span>Выйти</span>
          </button>
        </div>
      </section>

      {/* 4-column Summary Strip */}
      <section aria-label="Сводка по бронированиям" className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <div className="bg-white border border-slate-200 rounded-xl p-5">
          <p className="text-xs font-medium text-slate-500">Всего бронирований</p>
          <p className="mt-2 text-2xl font-bold text-slate-900 tabular-nums">{stats.total}</p>
        </div>
        <div className="bg-white border border-slate-200 rounded-xl p-5">
          <p className="text-xs font-medium text-amber-700">Ожидают подтверждения</p>
          <p className="mt-2 text-2xl font-bold text-slate-900 tabular-nums">{stats.pending}</p>
        </div>
        <div className="bg-white border border-slate-200 rounded-xl p-5">
          <p className="text-xs font-medium text-emerald-700">Подтверждено</p>
          <p className="mt-2 text-2xl font-bold text-slate-900 tabular-nums">{stats.confirmed}</p>
        </div>
        <div className="bg-white border border-slate-200 rounded-xl p-5">
          <p className="text-xs font-medium text-slate-500">Отменено</p>
          <p className="mt-2 text-2xl font-bold text-slate-900 tabular-nums">{stats.cancelled}</p>
        </div>
      </section>

      {/* My Bookings Table / List */}
      <section className="bg-white border border-slate-200 rounded-xl overflow-hidden">
        <div className="p-5 border-b border-slate-200 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
          <h2 className="text-base font-semibold text-slate-900">Мои бронирования</h2>

          <div className="inline-flex items-center p-1 bg-slate-100 rounded-lg self-start">
            {(
              [
                { id: 'all', label: `Все (${stats.total})` },
                { id: 'pending', label: `Ожидают (${stats.pending})` },
                { id: 'confirmed', label: `Подтверждены (${stats.confirmed})` },
                { id: 'cancelled', label: `Отменены (${stats.cancelled})` },
              ] as { id: StatusFilter; label: string }[]
            ).map((tab) => (
              <button
                key={tab.id}
                type="button"
                onClick={() => setFilter(tab.id)}
                className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors whitespace-nowrap cursor-pointer ${
                  filter === tab.id
                    ? 'bg-white text-slate-900 shadow-xs'
                    : 'text-slate-600 hover:text-slate-900'
                }`}
              >
                {tab.label}
              </button>
            ))}
          </div>
        </div>

        {(error || actionError) && (
          <div
            role="alert"
            className="m-5 flex items-start gap-2 p-3 text-sm text-rose-800 bg-rose-50 border border-rose-200 rounded-lg"
          >
            <AlertCircle className="w-4 h-4 mt-0.5 shrink-0" aria-hidden="true" />
            <span>{actionError || error}</span>
          </div>
        )}

        {loading && bookings.length === 0 ? (
          <div className="p-6 space-y-3" aria-busy="true">
            {[1, 2, 3].map((n) => (
              <div key={n} className="h-14 bg-slate-100 rounded-lg animate-pulse" />
            ))}
          </div>
        ) : filteredBookings.length === 0 ? (
          <div className="p-10 text-center">
            <p className="text-sm font-medium text-slate-800">Нет бронирований в этой категории</p>
            <p className="mt-1 text-xs text-slate-500">
              Перейдите в раздел «Бронирование», чтобы выбрать ресурс и свободный слот.
            </p>
          </div>
        ) : (
          <div className="divide-y divide-slate-100">
            {filteredBookings.map((booking) => {
              const status = normalizeBookingStatus(booking.status);
              const meta = getBookingStatusMeta(status);
              const resourceName =
                resourcesById[booking.resourceId]?.name ?? `Ресурс ${booking.resourceId.slice(0, 8)}…`;
              const deadline = getCheckInDeadlineInfo(booking);
              const isPending = status === BookingStatus.Pending;
              const isBusy = busyBookingId === booking.id;

              return (
                <div
                  key={booking.id}
                  className="p-5 flex flex-col lg:flex-row lg:items-center justify-between gap-4 hover:bg-slate-50/60 transition-colors"
                >
                  <div className="min-w-0 space-y-1">
                    <div className="flex flex-wrap items-center gap-3">
                      <button
                        type="button"
                        onClick={() => onNavigateToResource(booking.resourceId, booking.from)}
                        className="text-sm font-semibold text-slate-900 hover:text-blue-700 text-left cursor-pointer"
                      >
                        {resourceName}
                      </button>
                      <span aria-hidden="true" className="text-slate-300">·</span>
                      <span className={`inline-flex items-center gap-1 text-xs font-semibold ${meta.textColor}`}>
                        {status === BookingStatus.Confirmed ? (
                          <CheckCircle2 className="w-3.5 h-3.5" aria-hidden="true" />
                        ) : status === BookingStatus.Pending ? (
                          <Clock className="w-3.5 h-3.5" aria-hidden="true" />
                        ) : (
                          <XCircle className="w-3.5 h-3.5" aria-hidden="true" />
                        )}
                        {meta.label}
                      </span>
                    </div>

                    <div className="flex flex-wrap items-center gap-2 text-xs text-slate-600 tabular-nums">
                      <span className="font-mono text-slate-800">
                        {formatDateTimeRu(booking.from)} — {formatTimeHHMM(booking.to)}
                      </span>
                      <span aria-hidden="true">·</span>
                      <span className="font-mono text-slate-500">№ {booking.id.slice(0, 8)}</span>
                      {isPending && (
                        <>
                          <span aria-hidden="true">·</span>
                          <span
                            className={
                              deadline.urgency === 'overdue'
                                ? 'text-rose-700 font-medium'
                                : deadline.urgency === 'warning'
                                ? 'text-amber-700 font-medium'
                                : 'text-slate-600'
                            }
                          >
                            {deadline.label}
                          </span>
                        </>
                      )}
                    </div>
                  </div>

                  <div className="flex items-center gap-2 shrink-0">
                    {isPending && (
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => handleConfirm(booking.id)}
                        className="inline-flex items-center gap-1.5 px-3.5 py-2 text-xs font-medium text-white bg-emerald-600 hover:bg-emerald-700 disabled:opacity-50 rounded-lg whitespace-nowrap cursor-pointer"
                      >
                        <CheckCircle2 className="w-3.5 h-3.5" aria-hidden="true" />
                        <span>Подтвердить</span>
                      </button>
                    )}

                    {(isPending || status === BookingStatus.Confirmed) && (
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => handleCancel(booking.id)}
                        className="inline-flex items-center gap-1.5 px-3.5 py-2 text-xs font-medium text-rose-700 bg-white border border-rose-200 hover:bg-rose-50 disabled:opacity-50 rounded-lg whitespace-nowrap cursor-pointer"
                      >
                        <Trash2 className="w-3.5 h-3.5" aria-hidden="true" />
                        <span>Отменить</span>
                      </button>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </section>

      {/* Lookup Booking by ID */}
      <section className="bg-white border border-slate-200 rounded-xl p-6">
        <h2 className="text-base font-semibold text-slate-900">
          Проверка статуса брони по номеру
        </h2>
        <p className="mt-1 text-xs text-slate-600">
          Введите номер бронирования для получения актуального статуса.
        </p>

        <form onSubmit={handleLookup} className="mt-4 flex flex-col sm:flex-row gap-3">
          <div className="relative flex-1">
            <label htmlFor="booking-lookup-id" className="sr-only">
              Номер бронирования
            </label>
            <Search
              className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none"
              aria-hidden="true"
            />
            <input
              id="booking-lookup-id"
              type="text"
              value={lookupId}
              onChange={(e) => setLookupId(e.target.value)}
              placeholder="Введите номер бронирования"
              className="w-full pl-9 pr-3 py-2 text-sm font-mono bg-slate-50 border border-slate-200 rounded-lg focus:bg-white focus:outline-none focus:ring-2 focus:ring-blue-600"
            />
          </div>
          <button
            type="submit"
            disabled={lookupLoading}
            className="px-4 py-2 text-sm font-medium text-white bg-slate-900 hover:bg-slate-800 disabled:opacity-60 rounded-lg whitespace-nowrap shrink-0 cursor-pointer"
          >
            {lookupLoading ? 'Поиск...' : 'Проверить'}
          </button>
        </form>

        {lookupError && (
          <p role="alert" className="mt-3 text-sm text-rose-700">
            {lookupError}
          </p>
        )}

        {lookupResult && (
          <div className="mt-4 p-4 bg-slate-50 border border-slate-200 rounded-lg text-sm space-y-1 tabular-nums">
            <p className="font-mono text-xs text-slate-500">Номер: {lookupResult.id}</p>
            <p className="font-semibold text-slate-900">
              {resourcesById[lookupResult.resourceId]?.name ?? lookupResult.resourceId}
            </p>
            <p className="text-slate-700">
              Интервал: {formatDateTimeRu(lookupResult.from)} — {formatTimeHHMM(lookupResult.to)}
            </p>
            <p className="text-slate-700">
              Статус: <span className="font-semibold">{getBookingStatusMeta(lookupResult.status).label}</span>
              {' · '}Подтверждено: {lookupResult.confirmed ? 'Да' : 'Нет'}
            </p>
          </div>
        )}
      </section>
    </div>
  );
}
