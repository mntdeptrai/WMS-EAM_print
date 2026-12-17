import { invoke } from '@tauri-apps/api/core';
import { listen } from '@tauri-apps/api/event';
import type { AppConfig } from '../types';

export interface SerialPortInfo {
  port_name: string;
  description: string;
}

export interface RfidStatus {
  reader_connected: boolean;
  reader_port: string;
  scanner_connected: boolean;
  scanner_port: string;
  power_dbm: number;
  rssi_filter: number;
  beep: boolean;
  message: string;
}

export interface RfidTagEvent {
  epc: string;
  rssi: number;
  source: string;
}

export async function listRfidPorts(): Promise<SerialPortInfo[]> {
  try {
    return await invoke<SerialPortInfo[]>('rfid_list_ports');
  } catch {
    return [];
  }
}

export async function getRfidStatus(): Promise<RfidStatus | null> {
  try {
    return await invoke<RfidStatus>('rfid_get_status');
  } catch {
    return null;
  }
}

export async function applyRfidConfig(cfg: AppConfig): Promise<RfidStatus | null> {
  try {
    return await invoke<RfidStatus>('rfid_apply_config', {
      readerPort: cfg.rfidReaderPort || 'AUTO',
      scannerPort: cfg.rfidScannerPort || 'AUTO',
      powerDbm: Math.max(5, Math.min(30, Math.round(cfg.rfidPowerDbm || 30))),
      rssiFilter: Math.max(0, Math.min(100, Math.round(cfg.rfidRssiFilter || 0))),
      beep: cfg.rfidBeep !== false,
    });
  } catch {
    return null;
  }
}

export async function stopRfid(): Promise<RfidStatus | null> {
  try {
    return await invoke<RfidStatus>('rfid_stop');
  } catch {
    return null;
  }
}

export function subscribeRfidTag(handler: (ev: RfidTagEvent) => void): () => void {
  let unlisten: (() => void) | null = null;
  let active = true;
  void listen<RfidTagEvent>('rfid-tag', (e) => {
    if (active && e.payload?.epc) handler(e.payload);
  })
    .then((fn) => {
      if (!active) fn();
      else unlisten = fn;
    })
    .catch(() => {});
  return () => {
    active = false;
    if (unlisten) unlisten();
  };
}

export function subscribeRfidStatus(handler: (st: RfidStatus) => void): () => void {
  let unlisten: (() => void) | null = null;
  let active = true;
  void listen<RfidStatus>('rfid-status', (e) => {
    if (active && e.payload) handler(e.payload);
  })
    .then((fn) => {
      if (!active) fn();
      else unlisten = fn;
    })
    .catch(() => {});
  return () => {
    active = false;
    if (unlisten) unlisten();
  };
}
