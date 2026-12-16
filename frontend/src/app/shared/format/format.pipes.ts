import { Pipe, PipeTransform } from '@angular/core';
import { formatDateOnly, formatLaPaz, LaPazFormat } from './date-time';
import { formatKm } from './distance';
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

@Pipe({ name: 'dateOnly' })
export class DateOnlyPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatDateOnly(value);
  }
}

@Pipe({ name: 'km' })
export class KmPipe implements PipeTransform {
  transform(meters: number | null | undefined): string {
    return formatKm(meters);
  }
}
