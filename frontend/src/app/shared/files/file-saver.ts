import { DOCUMENT, inject, InjectionToken } from '@angular/core';

export type FileSaver = (blob: Blob, filename: string) => void;

export const FILE_SAVER = new InjectionToken<FileSaver>('FILE_SAVER', {
  providedIn: 'root',
  factory: () => {
    const document = inject(DOCUMENT);
    return (blob, filename) => {
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = filename;
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    };
  },
});
