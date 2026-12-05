import { X } from 'lucide-react';
import { useEffect, useState, type FormEvent } from 'react';

interface ResourceModalProps {
  open: boolean;
  mode: 'create' | 'edit';
  initialName?: string;
  submitting: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (name: string) => Promise<void>;
}

export function ResourceModal({
  open,
  mode,
  initialName = '',
  submitting,
  error,
  onClose,
  onSubmit,
}: ResourceModalProps) {
  const [name, setName] = useState(initialName);
  const [validationError, setValidationError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setName(initialName);
      setValidationError(null);
    }
  }, [open, initialName]);

  if (!open) return null;

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!name.trim()) {
      setValidationError('Название ресурса не может быть пустым.');
      return;
    }
    setValidationError(null);
    await onSubmit(name.trim());
  };

  const displayError = validationError || error;

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40"
      role="dialog"
      aria-modal="true"
      aria-labelledby="resource-modal-title"
    >
      <div className="w-full max-w-md bg-white border border-slate-200 rounded-xl p-6 shadow-lg">
        <div className="flex items-center justify-between gap-4">
          <h2 id="resource-modal-title" className="text-lg font-semibold text-slate-900">
            {mode === 'create' ? 'Создать новый ресурс' : 'Редактировать ресурс'}
          </h2>
          <button
            type="button"
            onClick={onClose}
            aria-label="Закрыть окно"
            className="p-1.5 text-slate-500 hover:text-slate-900 hover:bg-slate-100 rounded-lg cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <p className="mt-1.5 text-sm text-slate-600">
          {mode === 'create'
            ? 'Укажите название переговорной комнаты, оборудования или стенда.'
            : 'Измените название ресурса. Доступно только владельцу ресурса.'}
        </p>

        <form onSubmit={handleSubmit} className="mt-5 space-y-4">
          <div>
            <label htmlFor="resource-name-input" className="block text-sm font-medium text-slate-700">
              Название ресурса
            </label>
            <input
              id="resource-name-input"
              type="text"
              autoFocus
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="Например, Переговорная «Вега» (8 мест)"
              className="mt-1.5 w-full px-3.5 py-2 text-sm bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600"
            />
          </div>

          {displayError && (
            <p role="alert" className="text-sm text-rose-700 bg-rose-50 border border-rose-200 rounded-lg px-3 py-2">
              {displayError}
            </p>
          )}

          <div className="flex items-center justify-end gap-3 pt-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 text-sm font-medium text-slate-700 bg-slate-100 hover:bg-slate-200 rounded-lg cursor-pointer"
            >
              Отмена
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="px-4 py-2 text-sm font-medium text-white bg-blue-700 hover:bg-blue-800 disabled:opacity-60 rounded-lg cursor-pointer"
            >
              {submitting ? 'Сохранение...' : mode === 'create' ? 'Создать' : 'Сохранить'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
