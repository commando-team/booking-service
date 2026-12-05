import { Bell, BellOff, ChevronLeft, ChevronRight, Pencil, Search, Trash2 } from 'lucide-react';
import type { GetResourceResponse, PagedResult } from '../types/api';

interface ResourcesSidebarProps {
  pagedResources: PagedResult<GetResourceResponse> | null;
  loading: boolean;
  error: string | null;
  search: string;
  onlyMine: boolean;
  page: number;
  pageSize: number;
  selectedResourceId: string | null;
  currentUserId: string;
  subscribedResourceIds: string[];
  onSearchChange: (val: string) => void;
  onOnlyMineChange: (val: boolean) => void;
  onPageChange: (page: number) => void;
  onPageSizeChange: (size: number) => void;
  onSelectResource: (id: string) => void;
  onEditResource: (resource: GetResourceResponse) => void;
  onDeleteResource: (resource: GetResourceResponse) => void;
  onToggleSubscription: (resourceId: string) => void;
  onRetry: () => void;
}

export function ResourcesSidebar({
  pagedResources,
  loading,
  error,
  search,
  onlyMine,
  page,
  pageSize,
  selectedResourceId,
  currentUserId,
  subscribedResourceIds,
  onSearchChange,
  onOnlyMineChange,
  onPageChange,
  onPageSizeChange,
  onSelectResource,
  onEditResource,
  onDeleteResource,
  onToggleSubscription,
  onRetry,
}: ResourcesSidebarProps) {
  const items = pagedResources?.items ?? [];
  const totalCount = pagedResources?.totalCount ?? 0;
  const totalPages = pagedResources?.totalPages ?? 0;

  return (
    <aside
      aria-label="Каталог ресурсов"
      className="bg-white border border-slate-200 rounded-xl flex flex-col"
    >
      <div className="p-5 border-b border-slate-200 space-y-3.5">
        <div className="flex items-center justify-between gap-2">
          <h2 className="text-base font-semibold text-slate-900">Ресурсы</h2>
          <span className="text-xs text-slate-500 tabular-nums">
            Всего: {totalCount}
          </span>
        </div>

        {/* Search input */}
        <div className="relative">
          <label htmlFor="resource-search" className="sr-only">
            Поиск ресурса по названию
          </label>
          <Search
            className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none"
            aria-hidden="true"
          />
          <input
            id="resource-search"
            type="search"
            value={search}
            onChange={(e) => onSearchChange(e.target.value)}
            placeholder="Поиск комнаты или ресурса..."
            className="w-full pl-9 pr-3 py-2 text-sm bg-slate-50 border border-slate-200 rounded-lg focus:bg-white focus:outline-none focus:ring-2 focus:ring-blue-600"
          />
        </div>

        {/* Filter & PageSize row */}
        <div className="flex items-center justify-between gap-3">
          <label className="inline-flex items-center gap-2 text-xs font-medium text-slate-700 cursor-pointer select-none">
            <input
              type="checkbox"
              checked={onlyMine}
              onChange={(e) => onOnlyMineChange(e.target.checked)}
              className="w-4 h-4 rounded border-slate-300 text-blue-700 focus:ring-blue-600"
            />
            <span>Только мои</span>
          </label>

          <div className="flex items-center gap-1.5">
            <label htmlFor="resource-page-size" className="text-xs text-slate-500">
              На стр.:
            </label>
            <select
              id="resource-page-size"
              value={pageSize}
              onChange={(e) => onPageSizeChange(Number(e.target.value))}
              className="text-xs font-medium text-slate-700 bg-slate-50 border border-slate-200 rounded-md px-2 py-1 focus:outline-none focus:ring-2 focus:ring-blue-600"
            >
              <option value={6}>6</option>
              <option value={10}>10</option>
              <option value={20}>20</option>
              <option value={50}>50</option>
            </select>
          </div>
        </div>
      </div>

      {/* Resource items list */}
      <div className="divide-y divide-slate-100 flex-1">
        {loading && items.length === 0 ? (
          <div className="p-4 space-y-3" aria-busy="true" aria-label="Загрузка ресурсов">
            {[1, 2, 3, 4].map((n) => (
              <div key={n} className="h-14 bg-slate-100 rounded-lg animate-pulse" />
            ))}
          </div>
        ) : error ? (
          <div className="p-6 text-center space-y-3">
            <p className="text-sm text-rose-700">{error}</p>
            <button
              type="button"
              onClick={onRetry}
              className="px-3 py-1.5 text-xs font-medium text-slate-800 bg-slate-100 hover:bg-slate-200 rounded-lg cursor-pointer"
            >
              Повторить запрос
            </button>
          </div>
        ) : items.length === 0 ? (
          <div className="p-6 text-center">
            <p className="text-sm font-medium text-slate-800">Ресурсы не найдены</p>
            <p className="mt-1 text-xs text-slate-500">
              Измените параметры поиска или создайте новый ресурс.
            </p>
          </div>
        ) : (
          items.map((resource) => {
            const isSelected = resource.id === selectedResourceId;
            const isOwner = resource.ownerId === currentUserId;
            const isSubscribed = subscribedResourceIds.includes(resource.id);
            const activeCount = resource.bookedSlots?.length ?? 0;

            return (
              <div
                key={resource.id}
                className={`p-4 transition-colors ${
                  isSelected ? 'bg-blue-50/70' : 'hover:bg-slate-50'
                }`}
              >
                <div className="flex items-start justify-between gap-2">
                  <button
                    type="button"
                    onClick={() => onSelectResource(resource.id)}
                    aria-pressed={isSelected}
                    className="text-left min-w-0 flex-1 cursor-pointer focus-visible:outline-2 focus-visible:outline-blue-600 rounded"
                  >
                    <p
                      className={`text-sm font-semibold truncate ${
                        isSelected ? 'text-blue-900' : 'text-slate-900'
                      }`}
                    >
                      {resource.name}
                    </p>
                    <p className="mt-1 text-xs text-slate-500 tabular-nums">
                      <span>Броней на 7 дн.: {activeCount}</span>
                      {isOwner && (
                        <>
                          <span aria-hidden="true"> · </span>
                          <span className="text-slate-700 font-medium">Ваш ресурс</span>
                        </>
                      )}
                    </p>
                  </button>

                  <div className="flex items-center gap-1 shrink-0">
                    <button
                      type="button"
                      onClick={() => onToggleSubscription(resource.id)}
                      aria-label={
                        isSubscribed
                          ? `Отписаться от уведомлений по "${resource.name}"`
                          : `Подписаться на уведомления по "${resource.name}"`
                      }
                      title={
                        isSubscribed
                          ? 'Вы подписаны на уведомления по этому ресурсу'
                          : 'Подписаться на уведомления по ресурсу'
                      }
                      className={`p-1.5 rounded-md transition-colors cursor-pointer ${
                        isSubscribed
                          ? 'text-blue-700 bg-blue-100/70 hover:bg-blue-100'
                          : 'text-slate-400 hover:text-slate-700 hover:bg-slate-100'
                      }`}
                    >
                      {isSubscribed ? (
                        <Bell className="w-3.5 h-3.5" aria-hidden="true" />
                      ) : (
                        <BellOff className="w-3.5 h-3.5" aria-hidden="true" />
                      )}
                    </button>

                    {isOwner && (
                      <>
                        <button
                          type="button"
                          onClick={() => onEditResource(resource)}
                          aria-label={`Переименовать "${resource.name}"`}
                          className="p-1.5 text-slate-400 hover:text-slate-800 hover:bg-slate-100 rounded-md cursor-pointer"
                        >
                          <Pencil className="w-3.5 h-3.5" aria-hidden="true" />
                        </button>
                        <button
                          type="button"
                          onClick={() => onDeleteResource(resource)}
                          aria-label={`Удалить "${resource.name}"`}
                          className="p-1.5 text-slate-400 hover:text-rose-700 hover:bg-rose-50 rounded-md cursor-pointer"
                        >
                          <Trash2 className="w-3.5 h-3.5" aria-hidden="true" />
                        </button>
                      </>
                    )}
                  </div>
                </div>
              </div>
            );
          })
        )}
      </div>

      {/* Pagination footer */}
      {totalPages > 1 && (
        <div className="px-4 py-3 border-t border-slate-200 flex items-center justify-between text-xs text-slate-600 tabular-nums">
          <span>
            Стр. {page} из {totalPages}
          </span>
          <div className="flex items-center gap-1">
            <button
              type="button"
              disabled={page <= 1}
              onClick={() => onPageChange(page - 1)}
              aria-label="Предыдущая страница"
              className="p-1.5 rounded-md border border-slate-200 hover:bg-slate-50 disabled:opacity-40 cursor-pointer"
            >
              <ChevronLeft className="w-4 h-4" aria-hidden="true" />
            </button>
            <button
              type="button"
              disabled={page >= totalPages}
              onClick={() => onPageChange(page + 1)}
              aria-label="Следующая страница"
              className="p-1.5 rounded-md border border-slate-200 hover:bg-slate-50 disabled:opacity-40 cursor-pointer"
            >
              <ChevronRight className="w-4 h-4" aria-hidden="true" />
            </button>
          </div>
        </div>
      )}
    </aside>
  );
}
