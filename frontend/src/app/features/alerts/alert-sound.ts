import { InjectionToken } from '@angular/core';

export const ALERT_SOUND_STORAGE_KEY = 'mibus.panel.alertas.sonido';

const SAMPLE_RATE = 8000;
const TONES: readonly { frequency: number; startS: number; durationS: number }[] = [
  { frequency: 880, startS: 0, durationS: 0.16 },
  { frequency: 1175, startS: 0.22, durationS: 0.22 },
];
const TOTAL_S = 0.5;
const FADE_S = 0.02;
const AMPLITUDE = 90;

export interface AlertSound {
  play(): Promise<boolean>;
}

export function alertToneWav(): Uint8Array {
  const samples = Math.round(SAMPLE_RATE * TOTAL_S);
  const bytes = new Uint8Array(44 + samples);
  const view = new DataView(bytes.buffer);
  const writeText = (offset: number, text: string) => {
    for (let i = 0; i < text.length; i++) {
      bytes[offset + i] = text.charCodeAt(i);
    }
  };
  writeText(0, 'RIFF');
  view.setUint32(4, 36 + samples, true);
  writeText(8, 'WAVE');
  writeText(12, 'fmt ');
  view.setUint32(16, 16, true);
  view.setUint16(20, 1, true);
  view.setUint16(22, 1, true);
  view.setUint32(24, SAMPLE_RATE, true);
  view.setUint32(28, SAMPLE_RATE, true);
  view.setUint16(32, 1, true);
  view.setUint16(34, 8, true);
  writeText(36, 'data');
  view.setUint32(40, samples, true);
  for (let i = 0; i < samples; i++) {
    const t = i / SAMPLE_RATE;
    let value = 0;
    for (const tone of TONES) {
      const local = t - tone.startS;
      if (local >= 0 && local < tone.durationS) {
        const envelope = Math.min(1, local / FADE_S, (tone.durationS - local) / FADE_S);
        value += Math.sin(2 * Math.PI * tone.frequency * local) * envelope;
      }
    }
    bytes[44 + i] = Math.round(128 + AMPLITUDE * value);
  }
  return bytes;
}

export function alertToneDataUri(): string {
  let binary = '';
  for (const byte of alertToneWav()) {
    binary += String.fromCharCode(byte);
  }
  return `data:audio/wav;base64,${btoa(binary)}`;
}

export class ToneAlertSound implements AlertSound {
  private audio: HTMLAudioElement | null = null;

  async play(): Promise<boolean> {
    try {
      this.audio ??= new Audio(alertToneDataUri());
      this.audio.currentTime = 0;
      await this.audio.play();
      return true;
    } catch {
      return false;
    }
  }
}

export const ALERT_SOUND = new InjectionToken<AlertSound>('ALERT_SOUND', {
  providedIn: 'root',
  factory: () => new ToneAlertSound(),
});

export function readAlertSoundPreference(): boolean {
  try {
    return localStorage.getItem(ALERT_SOUND_STORAGE_KEY) === 'on';
  } catch {
    return false;
  }
}

export function storeAlertSoundPreference(enabled: boolean): void {
  try {
    localStorage.setItem(ALERT_SOUND_STORAGE_KEY, enabled ? 'on' : 'off');
  } catch {
    return;
  }
}
