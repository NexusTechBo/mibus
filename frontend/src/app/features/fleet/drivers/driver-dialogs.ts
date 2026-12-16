import { Dialog } from '@angular/cdk/dialog';
import { DriverDetailResponse } from '../../../api/models/driver-detail-response';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { DriverFormData, DriverFormDialog, DriverFormResult } from './driver-form-dialog';

export { showPin } from './pin-dialog';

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
