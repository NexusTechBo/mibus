import { TestBed } from '@angular/core/testing';
import { FILE_SAVER } from './file-saver';

describe('FILE_SAVER', () => {
  const originalCreate = URL.createObjectURL;
  const originalRevoke = URL.revokeObjectURL;

  afterEach(() => {
    URL.createObjectURL = originalCreate;
    URL.revokeObjectURL = originalRevoke;
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  it('descarga el Blob con su nombre y libera la URL después', () => {
    vi.useFakeTimers();
    const create = vi.fn().mockReturnValue('blob:reporte');
    const revoke = vi.fn();
    URL.createObjectURL = create;
    URL.revokeObjectURL = revoke;
    const clicked: { href: string; download: string }[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      clicked.push({ href: this.getAttribute('href') ?? '', download: this.download });
    });

    const blob = new Blob(['xlsx']);
    TestBed.inject(FILE_SAVER)(blob, 'operacion_105.xlsx');

    expect(create).toHaveBeenCalledWith(blob);
    expect(clicked).toEqual([{ href: 'blob:reporte', download: 'operacion_105.xlsx' }]);
    expect(revoke).not.toHaveBeenCalled();
    vi.advanceTimersByTime(1000);
    expect(revoke).toHaveBeenCalledWith('blob:reporte');
  });
});
