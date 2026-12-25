import { invoke } from '@tauri-apps/api/core';
import pkg from '../../package.json';

const GITHUB_API_BASE = 'https://api.github.com';
const LATEST_RELEASE_ENDPOINT = '/repos/mntdeptrai/WMS-EAM_print/releases/latest';

export interface AppUpdateInfo {
  tagName: string;
  currentVersion: string;
  downloadUrl: string;
}

function parseSemver(raw: string): [number, number, number] | null {
  const clean = raw.trim().replace(/^[vV]/, '').split('-')[0];
  const parts = clean.split('.').map((p) => Number.parseInt(p, 10));
  if (parts.length < 2 || Number.isNaN(parts[0]) || Number.isNaN(parts[1])) return null;
  return [parts[0], parts[1], Number.isNaN(parts[2]) ? 0 : parts[2]];
}

function isNewerVersion(remote: string, current: string): boolean {
  const r = parseSemver(remote);
  const c = parseSemver(current);
  if (!r || !c) return false;
  if (r[0] !== c[0]) return r[0] > c[0];
  if (r[1] !== c[1]) return r[1] > c[1];
  return r[2] > c[2];
}

export async function checkMacosUpdate(): Promise<AppUpdateInfo | null> {
  const currentVersion = String(pkg.version || '1.0.0');
  try {
    let rawBody = '';
    try {
      const res = await invoke<{ ok: boolean; status: number; body: string }>('api_request', {
        method: 'GET',
        baseUrl: GITHUB_API_BASE,
        endpoint: LATEST_RELEASE_ENDPOINT,
        body: null,
      });
      if (!res.ok || !res.body) return null;
      rawBody = res.body;
    } catch {
      const r = await fetch(`${GITHUB_API_BASE}${LATEST_RELEASE_ENDPOINT}`, {
        headers: { Accept: 'application/vnd.github+json' },
      });
      if (!r.ok) return null;
      rawBody = await r.text();
    }

    const data = JSON.parse(rawBody) as {
      tag_name?: string;
      html_url?: string;
      assets?: Array<{ name?: string; browser_download_url?: string }>;
    };
    const tagName = String(data.tag_name || '').trim();
    if (!tagName || !isNewerVersion(tagName, currentVersion)) return null;

    const dmgAsset = (data.assets || []).find((a) =>
      String(a.name || '')
        .toLowerCase()
        .endsWith('.dmg'),
    );
    const downloadUrl = String(dmgAsset?.browser_download_url || data.html_url || '').trim();
    if (!downloadUrl.startsWith('https://')) return null;

    return { tagName, currentVersion, downloadUrl };
  } catch {
    return null;
  }
}
