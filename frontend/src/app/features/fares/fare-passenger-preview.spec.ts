import { TestBed } from '@angular/core/testing';
import { fareTable } from '../../testing/panel-testing';
import { toDraftModel } from './fare-draft-model';
import { CARD_HOLDERS_NOTICE } from './fare-labels';
import { FarePassengerPreview } from './fare-passenger-preview';

describe('FarePassengerPreview', () => {
  it('muestra la tabla como en la app: Bs —, descuentos calculados, notas y aviso del carnet', async () => {
    const fixture = TestBed.createComponent(FarePassengerPreview);
    fixture.componentRef.setInput('model', toDraftModel(fareTable()));
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const rows = [...element.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')].map((cell) => cell.textContent?.trim()),
    );
    expect(rows).toEqual([
      ['Dentro de Cochabamba', 'Bs 3,00', 'Bs 2,00', 'Bs 1,50'],
      ['Cochabamba ↔ Quillacollo', 'Bs 4,00', 'Bs —', 'Bs 2,00'],
      ['Dentro de Quillacollo', 'Bs 2,90', 'Bs 1,50', 'Bs 1,50'],
    ]);
    expect(element.querySelector('thead')?.textContent).toContain('Estud.');
    expect(element.querySelector('thead')?.textContent).toContain('Adulto m.');
    expect(element.textContent).toContain('Así lo ve el pasajero');
    expect(element.textContent).toContain('Adulto mayor: 50 % menos que la General.');
    expect(element.textContent).toContain(CARD_HOLDERS_NOTICE);
  });

  it('sin tramos lo dice', async () => {
    const fixture = TestBed.createComponent(FarePassengerPreview);
    fixture.componentRef.setInput('model', toDraftModel(fareTable({ rules: [] })));
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain('Aún no hay tramos.');
  });
});
