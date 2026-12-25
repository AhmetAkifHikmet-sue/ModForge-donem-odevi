'use client';

import { useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { AdminGameDto, AdminModDto, AdminUserDto, ModDetail } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface GamesTabProps {
  games: AdminGameDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminGamesTab({ games, locale, onRefresh }: GamesTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [editingGame, setEditingGame] = useState<AdminGameDto | null>(null);
  const [slug, setSlug] = useState('');
  const [name, setName] = useState('');
  const [genre, setGenre] = useState('');
  const [description, setDescription] = useState('');
  const [isBusy, setIsBusy] = useState(false);

  const reset = () => {
    setEditingGame(null);
    setSlug('');
    setName('');
    setGenre('');
    setDescription('');
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsBusy(true);
    try {
      if (editingGame) {
        const payload = {
          name: name.trim(),
          description: description.trim(),
          genre: genre.trim() || null,
          developer: editingGame.developer ?? null,
          releaseYear: editingGame.releaseYear ?? null,
          coverImageUrl: editingGame.coverImageUrl ?? null,
          bannerImageUrl: editingGame.bannerImageUrl ?? null,
          isActive: editingGame.isActive,
        };
        await apiFetch(`${API_ROUTES.admin.games}/${editingGame.id}`, { method: 'PUT', locale, body: JSON.stringify(payload) });
        showToast(isEn ? 'Game updated.' : 'Oyun güncellendi.');
      } else {
        const payload = {
          name: name.trim(),
          slug: slug.trim() || null,
          description: description.trim(),
          coverImageUrl: null,
          bannerImageUrl: null,
          genre: genre.trim() || null,
          developer: null,
          releaseYear: null,
        };
        await apiFetch(API_ROUTES.games, { method: 'POST', locale, body: JSON.stringify(payload) });
        showToast(isEn ? 'Game added.' : 'Oyun eklendi.');
      }
      reset();
      await onRefresh();
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Save failed.' : 'Kaydedilemedi.', 'danger');
    } finally {
      setIsBusy(false);
    }
  };

  const handleDelete = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.games}/${id}`, { method: 'DELETE', locale });
      await onRefresh();
      showToast(isEn ? 'Game deleted.' : 'Oyun silindi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Delete failed.' : 'Silinemedi.', 'danger');
    }
  };

  return (
    <div className="row g-3">
      <div className="col-12 col-lg-4">
        <form onSubmit={handleSave} className="mf-surface p-4 d-flex flex-column gap-2">
          <h2 className="h6 mb-1">{editingGame ? (isEn ? 'Edit Game' : 'Oyun Düzenle') : isEn ? 'Add Game' : 'Yeni Oyun Ekle'}</h2>
          <label htmlFor="agName" className="form-label small mb-0">{isEn ? 'Name' : 'Oyun Adı'}</label>
          <input id="agName" className="form-control form-control-sm" value={name} onChange={(e) => setName(e.target.value)} required />
          <label htmlFor="agSlug" className="form-label small mb-0">Slug</label>
          <input id="agSlug" className="form-control form-control-sm" value={slug} onChange={(e) => setSlug(e.target.value)} required disabled={Boolean(editingGame)} />
          <label htmlFor="agGenre" className="form-label small mb-0">{isEn ? 'Genre' : 'Tür'}</label>
          <input id="agGenre" className="form-control form-control-sm" value={genre} onChange={(e) => setGenre(e.target.value)} />
          <label htmlFor="agDesc" className="form-label small mb-0">{isEn ? 'Description' : 'Açıklama'}</label>
          <textarea id="agDesc" className="form-control form-control-sm" rows={2} value={description} onChange={(e) => setDescription(e.target.value)} />
          <div className="d-flex gap-2 mt-2">
            <button type="submit" className="btn mf-btn-accent btn-sm" disabled={isBusy}>
              {editingGame ? (isEn ? 'Update' : 'Güncelle') : isEn ? 'Save' : 'Ekle'}
            </button>
            {editingGame && <button type="button" className="btn btn-outline-secondary btn-sm" onClick={reset}>{isEn ? 'Cancel' : 'İptal'}</button>}
          </div>
        </form>
      </div>
      <div className="col-12 col-lg-8">
        <div className="mf-surface p-4">
          <h2 className="h6 mb-3">{isEn ? `Games (${games.length})` : `Oyunlar (${games.length})`}</h2>
          <div className="table-responsive">
            <table className="table table-sm align-middle mb-0">
              <thead>
                <tr>
                  <th>{isEn ? 'Game' : 'Oyun'}</th>
                  <th>Slug</th>
                  <th>{isEn ? 'Genre' : 'Tür'}</th>
                  <th className="text-end">{isEn ? 'Actions' : 'İşlemler'}</th>
                </tr>
              </thead>
              <tbody>
                {games.map((g) => (
                  <tr key={g.id}>
                    <td className="small fw-semibold">{g.name}</td>
                    <td className="small"><code>{g.slug}</code></td>
                    <td className="small mf-muted">{g.genre ?? '-'}</td>
                    <td className="text-end">
                      <div className="d-flex gap-1 justify-content-end">
                        <button
                          type="button"
                          className="btn btn-outline-info btn-sm py-0"
                          onClick={() => {
                            setEditingGame(g);
                            setName(g.name);
                            setSlug(g.slug);
                            setGenre(g.genre ?? '');
                            setDescription(g.description ?? '');
                          }}
                        >
                          {isEn ? 'Edit' : 'Düzenle'}
                        </button>
                        <button type="button" className="btn btn-outline-danger btn-sm py-0" onClick={() => void handleDelete(g.id)}>
                          {isEn ? 'Delete' : 'Sil'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  );
}

interface ModsTabProps {
  mods: AdminModDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminModsTab({ mods, locale, onRefresh }: ModsTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [editing, setEditing] = useState<AdminModDto | null>(null);
  const [editingDetail, setEditingDetail] = useState<ModDetail | null>(null);
  const [editTitle, setEditTitle] = useState('');
  const [editPrice, setEditPrice] = useState('0');
  const [editPaid, setEditPaid] = useState(false);

  const startEditMod = async (mod: AdminModDto) => {
    setEditing(mod);
    setEditTitle(mod.title);
    setEditPaid(mod.isPaid);
    setEditPrice((mod.priceCents / 100).toFixed(2));
    setEditingDetail(null);
    try {
      const detail = await apiFetch<ModDetail>(`${API_ROUTES.mods}/${mod.id}`, { locale });
      setEditingDetail(detail);
    } catch {
      // Preserve AdminModDto summary fields if full detail fetch fails.
    }
  };

  const handleSaveMod = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editing) return;
    try {
      await apiFetch(`${API_ROUTES.admin.mods}/${editing.id}`, {
        method: 'PUT',
        locale,
        body: JSON.stringify({
          title: editTitle.trim(),
          summary: editingDetail?.summary ?? editing.summary ?? editTitle.trim(),
          descriptionMarkdown: editingDetail?.descriptionMarkdown ?? editing.summary ?? editTitle.trim(),
          tags: editingDetail?.tags ?? null,
          thumbnailUrl: editingDetail?.thumbnailUrl ?? editing.thumbnailUrl ?? null,
          compatibleGameVersions: editingDetail?.compatibleGameVersions ?? null,
          isPaid: editPaid,
          priceCents: editPaid ? Math.round((Number.parseFloat(editPrice) || 0) * 100) : 0,
          status: editingDetail?.status ?? editing.status,
          isAdultContent: editingDetail?.isAdultContent ?? editing.isAdultContent,
        }),
      });
      setEditing(null);
      setEditingDetail(null);
      await onRefresh();
      showToast(isEn ? 'Mod updated.' : 'Mod güncellendi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Update failed.' : 'Güncellenemedi.', 'danger');
    }
  };

  const handleDeleteMod = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.mods}/${id}`, { method: 'DELETE', locale });
      await onRefresh();
      showToast(isEn ? 'Mod deleted.' : 'Mod silindi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Delete failed.' : 'Silinemedi.', 'danger');
    }
  };

  const handleDeleteFile = async (modId: string, fileId: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.mods}/${modId}/files/${fileId}`, { method: 'DELETE', locale });
      setEditingDetail((prev) =>
        prev && prev.id === modId ? { ...prev, files: prev.files.filter((f) => f.id !== fileId) } : prev
      );
      await onRefresh();
      showToast(isEn ? 'Mod file removed.' : 'Mod dosyası silindi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'File delete failed.' : 'Dosya silinemedi.', 'danger');
    }
  };

  return (
    <div className="mf-surface p-4 d-flex flex-column gap-3">
      <h2 className="h5 mb-0">{isEn ? `Mods Management (${mods.length})` : `Mod Yönetimi (${mods.length})`}</h2>

      {editing && (
        <form onSubmit={handleSaveMod} className="mf-elevated p-3 row g-2 align-items-end">
          <div className="col-12 col-md-5">
            <label htmlFor="amTitle" className="form-label small mb-1">{isEn ? 'Title' : 'Başlık'}</label>
            <input id="amTitle" className="form-control form-control-sm" value={editTitle} onChange={(e) => setEditTitle(e.target.value)} required />
          </div>
          <div className="col-6 col-md-2">
            <div className="form-check mb-1">
              <input id="amPaid" type="checkbox" className="form-check-input" checked={editPaid} onChange={(e) => setEditPaid(e.target.checked)} />
              <label htmlFor="amPaid" className="form-check-label small">{isEn ? 'Paid' : 'Ücretli'}</label>
            </div>
          </div>
          <div className="col-6 col-md-2">
            <label htmlFor="amPrice" className="form-label small mb-1">{isEn ? 'Price' : 'Fiyat'}</label>
            <input id="amPrice" type="number" step="0.01" className="form-control form-control-sm" value={editPrice} onChange={(e) => setEditPrice(e.target.value)} disabled={!editPaid} />
          </div>
          <div className="col-12 col-md-3 d-flex gap-2">
            <button type="submit" className="btn mf-btn-accent btn-sm">{isEn ? 'Save' : 'Kaydet'}</button>
            <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => { setEditing(null); setEditingDetail(null); }}>{isEn ? 'Cancel' : 'İptal'}</button>
          </div>
          {editingDetail && editingDetail.files.length > 0 && (
            <div className="col-12 pt-2 border-top d-flex flex-wrap gap-1 align-items-center" style={{ borderColor: 'var(--mf-border)' }}>
              <span className="small mf-muted me-1">{isEn ? 'Files:' : 'Dosyalar:'}</span>
              {editingDetail.files.map((f) => (
                <button
                  key={f.id}
                  type="button"
                  className="btn btn-outline-danger btn-sm py-0 px-2"
                  title={`${f.fileName} sil`}
                  onClick={() => void handleDeleteFile(editing.id, f.id)}
                >
                  {f.fileName} ×
                </button>
              ))}
            </div>
          )}
        </form>
      )}

      <div className="table-responsive">
        <table className="table table-sm align-middle mb-0">
          <thead>
            <tr>
              <th>{isEn ? 'Mod' : 'Mod'}</th>
              <th>{isEn ? 'Game' : 'Oyun'}</th>
              <th>{isEn ? 'Price' : 'Fiyat'}</th>
              <th>{isEn ? 'Files' : 'Dosyalar'}</th>
              <th className="text-end">{isEn ? 'Actions' : 'İşlemler'}</th>
            </tr>
          </thead>
          <tbody>
            {mods.map((m) => (
              <tr key={m.id}>
                <td className="small">
                  <div className="fw-semibold">{m.title}</div>
                  <div className="mf-muted">{m.authorName}</div>
                </td>
                <td className="small">{m.gameName}</td>
                <td className="small">
                  <span className={`badge ${m.isPaid && m.priceCents > 0 ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                    {m.isPaid && m.priceCents > 0 ? formatPrice(m.priceCents, locale) : isEn ? 'Free' : 'Ücretsiz'}
                  </span>
                </td>
                <td className="small mf-muted">{m.fileCount}</td>
                <td className="text-end">
                  <div className="d-flex gap-1 justify-content-end">
                    <button
                      type="button"
                      className="btn btn-outline-info btn-sm py-0"
                      onClick={() => void startEditMod(m)}
                    >
                      {isEn ? 'Edit' : 'Düzenle'}
                    </button>
                    <button type="button" className="btn btn-outline-danger btn-sm py-0" onClick={() => void handleDeleteMod(m.id)}>
                      {isEn ? 'Delete' : 'Sil'}
                    </button>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

interface UsersTabProps {
  users: AdminUserDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminUsersTab({ users, locale, onRefresh }: UsersTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [userName, setUserName] = useState('');
  const [email, setEmail] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState('Member');
  const [isBusy, setIsBusy] = useState(false);

  const handleCreateUser = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsBusy(true);
    try {
      await apiFetch(API_ROUTES.admin.users, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          userName: userName.trim(),
          email: email.trim(),
          password,
          displayName: displayName.trim() || userName.trim(),
          role,
          preferredLanguage: locale,
        }),
      });
      setUserName('');
      setEmail('');
      setDisplayName('');
      setPassword('');
      await onRefresh();
      showToast(isEn ? 'User created.' : 'Kullanıcı oluşturuldu.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Create failed.' : 'Oluşturulamadı.', 'danger');
    } finally {
      setIsBusy(false);
    }
  };

  const handleToggleActive = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.users}/${id}/toggle-active`, { method: 'POST', locale });
      await onRefresh();
      showToast(isEn ? 'User active state toggled.' : 'Kullanıcı aktiflik durumu değiştirildi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Toggle failed.' : 'İşlem başarısız.', 'danger');
    }
  };

  const handleDeleteUser = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.users}/${id}`, { method: 'DELETE', locale });
      await onRefresh();
      showToast(isEn ? 'User deleted.' : 'Kullanıcı silindi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Delete failed.' : 'Silinemedi.', 'danger');
    }
  };

  return (
    <div className="row g-3">
      <div className="col-12 col-lg-4">
        <form onSubmit={handleCreateUser} className="mf-surface p-4 d-flex flex-column gap-2">
          <h2 className="h6 mb-1">{isEn ? 'Create User' : 'Yeni Kullanıcı Oluştur'}</h2>
          <label htmlFor="auUser" className="form-label small mb-0">{isEn ? 'Username' : 'Kullanıcı Adı'}</label>
          <input id="auUser" className="form-control form-control-sm" value={userName} onChange={(e) => setUserName(e.target.value)} required />
          <label htmlFor="auEmail" className="form-label small mb-0">{isEn ? 'Email' : 'E-posta'}</label>
          <input id="auEmail" type="email" className="form-control form-control-sm" value={email} onChange={(e) => setEmail(e.target.value)} required />
          <label htmlFor="auDisplay" className="form-label small mb-0">{isEn ? 'Display Name' : 'Görünen Ad'}</label>
          <input id="auDisplay" className="form-control form-control-sm" value={displayName} onChange={(e) => setDisplayName(e.target.value)} />
          <label htmlFor="auPwd" className="form-label small mb-0">{isEn ? 'Password' : 'Şifre'}</label>
          <input id="auPwd" type="password" minLength={8} className="form-control form-control-sm" value={password} onChange={(e) => setPassword(e.target.value)} required />
          <label htmlFor="auRole" className="form-label small mb-0">{isEn ? 'Role' : 'Rol'}</label>
          <select id="auRole" className="form-select form-select-sm" value={role} onChange={(e) => setRole(e.target.value)}>
            <option value="Member">Member</option>
            <option value="ModAuthor">ModAuthor</option>
            <option value="Moderator">Moderator</option>
            <option value="Admin">Admin</option>
          </select>
          <button type="submit" className="btn mf-btn-accent btn-sm mt-2" disabled={isBusy}>
            {isEn ? 'Create' : 'Oluştur'}
          </button>
        </form>
      </div>
      <div className="col-12 col-lg-8">
        <div className="mf-surface p-4">
          <h2 className="h6 mb-3">{isEn ? `Users (${users.length})` : `Kullanıcılar (${users.length})`}</h2>
          <div className="table-responsive">
            <table className="table table-sm align-middle mb-0">
              <thead>
                <tr>
                  <th>{isEn ? 'User' : 'Kullanıcı'}</th>
                  <th>{isEn ? 'Roles' : 'Roller'}</th>
                  <th>{isEn ? 'Status' : 'Durum'}</th>
                  <th className="text-end">{isEn ? 'Actions' : 'İşlemler'}</th>
                </tr>
              </thead>
              <tbody>
                {users.map((u) => (
                  <tr key={u.id}>
                    <td className="small">
                      <div className="fw-semibold">{u.displayName}</div>
                      <div className="mf-muted">{u.email}</div>
                    </td>
                    <td className="small">
                      {u.roles.map((r) => (
                        <span key={r} className="badge text-bg-secondary me-1">{r}</span>
                      ))}
                    </td>
                    <td>
                      <span className={`badge ${u.isActive ? 'mf-badge-clean' : 'text-bg-danger'}`}>
                        {u.isActive ? (isEn ? 'Active' : 'Aktif') : isEn ? 'Frozen' : 'Donduruldu'}
                      </span>
                    </td>
                    <td className="text-end">
                      <div className="d-flex gap-1 justify-content-end">
                        <button type="button" className="btn btn-outline-warning btn-sm py-0" onClick={() => void handleToggleActive(u.id)}>
                          {u.isActive ? (isEn ? 'Freeze' : 'Dondur') : isEn ? 'Activate' : 'Aç'}
                        </button>
                        <button type="button" className="btn btn-outline-danger btn-sm py-0" onClick={() => void handleDeleteUser(u.id)}>
                          {isEn ? 'Delete' : 'Sil'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  );
}
