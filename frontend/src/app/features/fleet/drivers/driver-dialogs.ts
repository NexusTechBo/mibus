import { Dialog } from '@angular/cdk/dialog';
import { DriverDetailResponse } from '../../../api/models/driver-detail-response';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { DriverFormData, DriverFormDialog, DriverFormResult } from './driver-form-dialog';
import { PinDialog, PinDialogData } from './pin-dialog';

export function openDriverForm(
  dialog: Dialog,
  driver: DriverDetailResponse | null,
): Promise<DriverFormResult | undefined> {
  return dialogResult(
    openPanelDialog<DriverFormResult, DriverFormData, DriverFormDialog>(dialog, DriverFormDialog, {
      driver,
    }),
  );
}

export function showPin(dialog: Dialog, data: PinDialogData): Promise<unknown> {
  return dialogResult(
    openPanelDialog<void, PinDialogData, PinDialog>(dialog, PinDialog, data, {
      disableClose: true,
      width: '26rem',
    }),
  );
}
