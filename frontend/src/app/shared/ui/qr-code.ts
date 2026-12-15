import { ChangeDetectionStrategy, Component, input, resource } from '@angular/core';

interface QrMatrix {
  size: number;
  path: string;
}

const QUIET_ZONE = 2;

async function buildQrMatrix(text: string): Promise<QrMatrix> {
  const { default: qrcode } = await import('qrcode-generator');
  const qr = qrcode(0, 'M');
  qr.addData(text);
  qr.make();
  const count = qr.getModuleCount();
  const commands: string[] = [];
  for (let row = 0; row < count; row++) {
    for (let col = 0; col < count; col++) {
      if (qr.isDark(row, col)) {
        commands.push(`M${col + QUIET_ZONE} ${row + QUIET_ZONE}h1v1h-1z`);
      }
    }
  }
  return { size: count + QUIET_ZONE * 2, path: commands.join('') };
}

@Component({
  selector: 'app-qr-code',
  template: `
    @if (matrix.hasValue()) {
      <svg
        role="img"
        [attr.aria-label]="label()"
        class="size-full"
        shape-rendering="crispEdges"
        [attr.viewBox]="'0 0 ' + matrix.value().size + ' ' + matrix.value().size"
      >
        <rect width="100%" height="100%" fill="#ffffff" />
        <path fill="#0f1a17" [attr.d]="matrix.value().path" />
      </svg>
    } @else if (matrix.error()) {
      <p class="text-sm text-danger" role="alert">No se pudo generar el código QR.</p>
    } @else {
      <p class="text-sm text-muted" role="status">Generando código QR…</p>
    }
  `,
  host: { class: 'flex items-center justify-center' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QrCode {
  readonly text = input.required<string>();
  readonly label = input('Código QR');

  protected readonly matrix = resource({
    params: () => this.text(),
    loader: ({ params }) => buildQrMatrix(params),
  });
}
