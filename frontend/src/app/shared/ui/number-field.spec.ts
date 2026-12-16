import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form, max, min, required } from '@angular/forms/signals';
import { NumberField } from './number-field';

@Component({
  imports: [NumberField],
  template: `<app-number-field [field]="numberForm.capacity" label="Capacidad" hint="Pasajeros" />`,
})
class Host {
  readonly model = signal({ capacity: 30 });
  readonly numberForm = form(this.model, (path) => {
    required(path.capacity, { message: 'Ingrese la capacidad.' });
    min(path.capacity, 1, { message: 'Entre 1 y 100.' });
    max(path.capacity, 100, { message: 'Entre 1 y 100.' });
  });
}

describe('NumberField', () => {
  async function render() {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    const type = async (value: string) => {
      input.value = value;
      input.dispatchEvent(new Event('input'));
      input.dispatchEvent(new Event('blur'));
      await fixture.whenStable();
    };
    return { fixture, input, type, host: fixture.componentInstance };
  }

  it('entrega un número al escribir', async () => {
    const { host, input, type } = await render();
    expect(input.value).toBe('30');
    await type('45');
    expect(host.model().capacity).toBe(45);
    expect(input.getAttribute('aria-invalid')).toBe('false');
  });

  it('vacío entrega null y required lo marca con su mensaje', async () => {
    const { fixture, host, input, type } = await render();
    await type('');
    expect(host.model().capacity).toBeNull();
    expect(
      host.numberForm
        .capacity()
        .errors()
        .map((error) => error.kind),
    ).toEqual(['required']);
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(input.getAttribute('aria-describedby')?.split(' ')).toHaveLength(2);
    expect(fixture.nativeElement.textContent).toContain('Ingrese la capacidad.');
  });

  it('aplica los límites', async () => {
    const { fixture, type } = await render();
    await type('0');
    expect(fixture.nativeElement.textContent).toContain('Entre 1 y 100.');
    await type('101');
    expect(fixture.nativeElement.textContent).toContain('Entre 1 y 100.');
  });
});
