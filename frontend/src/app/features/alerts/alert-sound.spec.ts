import {
  ALERT_SOUND_STORAGE_KEY,
  alertToneDataUri,
  alertToneWav,
  readAlertSoundPreference,
  storeAlertSoundPreference,
  ToneAlertSound,
} from './alert-sound';

describe('sonido de alertas', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    localStorage.removeItem(ALERT_SOUND_STORAGE_KEY);
  });

  it('genera un WAV PCM de 8 bits propio, sin archivos externos', () => {
    const wav = alertToneWav();
    const text = (from: number, length: number) =>
      String.fromCharCode(...wav.slice(from, from + length));
    const view = new DataView(wav.buffer);
    expect(text(0, 4)).toBe('RIFF');
    expect(text(8, 4)).toBe('WAVE');
    expect(view.getUint32(24, true)).toBe(8000);
    expect(view.getUint16(34, true)).toBe(8);
    expect(view.getUint32(40, true)).toBe(wav.length - 44);
    expect(Math.max(...wav.slice(44))).toBeGreaterThan(200);
    expect(alertToneDataUri()).toMatch(/^data:audio\/wav;base64,UklGR/);
  });

  it('reproduce el tono con Audio e informa si el navegador lo bloqueó', async () => {
    const plays: string[] = [];
    let blocked = true;
    class FakeAudio {
      currentTime = 5;
      constructor(readonly src: string) {}
      play() {
        plays.push(this.src);
        return blocked ? Promise.reject(new Error('NotAllowedError')) : Promise.resolve();
      }
    }
    vi.stubGlobal('Audio', FakeAudio);
    const sound = new ToneAlertSound();
    await expect(sound.play()).resolves.toBe(false);
    blocked = false;
    await expect(sound.play()).resolves.toBe(true);
    expect(plays).toHaveLength(2);
    expect(plays[0]).toMatch(/^data:audio\/wav;base64,/);
  });

  it('recuerda la preferencia en este navegador (apagado por defecto)', () => {
    expect(readAlertSoundPreference()).toBe(false);
    storeAlertSoundPreference(true);
    expect(localStorage.getItem(ALERT_SOUND_STORAGE_KEY)).toBe('on');
    expect(readAlertSoundPreference()).toBe(true);
    storeAlertSoundPreference(false);
    expect(readAlertSoundPreference()).toBe(false);
  });
});
