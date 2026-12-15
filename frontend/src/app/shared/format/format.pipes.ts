import { Pipe, PipeTransform } from '@angular/core';
import { formatLaPaz, LaPazFormat } from './date-time';
import { formatBs } from './money';

@Pipe({ name: 'bs' })
export class BsPipe implements PipeTransform {
  transform(cents: number | null | undefined): string {
    return formatBs(cents);
  }
}

@Pipe({ name: 'laPaz' })
export class LaPazPipe implements PipeTransform {
  transform(value: string | Date | null | undefined, format: LaPazFormat = 'datetime'): string {
    return formatLaPaz(value, format);
  }
}
