import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { INVALID_MONEY_MESSAGE, MoneyField } from './money-field';

@Component({
  imports: [MoneyField],
  template: `<app-money-field
    [(value)]="amount"
    label="General, Dentro de Cochabamba"
    [error]="error()"
    [revealErrors]="reveal()"
  />`,
})
class Host {
  readonly amount = signal<number | null>(300);
  readonly error = signal<string | null>(null);
  readonly reveal = signal(false);
}

describe('MoneyField', () => {
  async function render() {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    const type = async (value: string) => {
      input.value = value;
      input.dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };
    const blur = async () => {
      input.dispatchEvent(new Event('blur'));
      await fixture.whenStable();
    };
    return { fixture, input, type, blur, host: fixture.componentInstance };
  }

  it('muestra centavos en bolivianos y entrega centavos al escribir', async () => {
    const { host, input, type, blur } = await render();
    expect(input.value).toBe('3,00');
    expect(input.getAttribute('aria-label')).toBe('General, Dentro de Cochabamba');
    await type('3,5');
    expect(host.amount()).toBe(350);
    expect(input.value).toBe('3,5');
    await blur();
    expect(input.value).toBe('3,50');
    await type('4.20');
    expect(host.amount()).toBe(420);
  });

  it('vacío queda por definir (null) y un texto inválido se marca', async () => {
    const { fixture, host, input, type, blur } = await render();
    await type('');
    expect(host.amount()).toBeNull();
    await type('tres');
    await blur();
    expect(Number.isNaN(host.amount())).toBe(true);
    expect(input.value).toBe('tres');
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(fixture.nativeElement.textContent).toContain(INVALID_MONEY_MESSAGE);
  });

  it('no marca el formato mientras se escribe: recién al salir del campo o al intentar guardar', async () => {
    const { fixture, host, input, type, blur } = await render();
    await type('3,');
    expect(Number.isNaN(host.amount())).toBe(true);
    expect(input.getAttribute('aria-invalid')).toBe('false');
    expect(fixture.nativeElement.textContent).not.toContain(INVALID_MONEY_MESSAGE);
    await blur();
    expect(input.getAttribute('aria-invalid')).toBe('true');
    await type('3,x');
    expect(fixture.nativeElement.textContent).not.toContain(INVALID_MONEY_MESSAGE);
    host.reveal.set(true);
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain(INVALID_MONEY_MESSAGE);
  });

  it('refleja los cambios externos y muestra el error que recibe', async () => {
    const { fixture, host, input } = await render();
    host.amount.set(1250);
    host.error.set('El monto debe ser mayor a cero.');
    await fixture.whenStable();
    expect(input.value).toBe('12,50');
    expect(input.getAttribute('aria-describedby')).toBeTruthy();
    expect(fixture.nativeElement.textContent).toContain('El monto debe ser mayor a cero.');
  });
});
