import { useI18n } from '@medvya/i18n';
import { Card, Table, TableBody, TableCell, TableHead, TableHeader, TablePagination, TableRow, TableState } from '@medvya/ui';
import { codeKey } from '../../schedule/domain/messages';
import type { TableView } from '../../table/domain/tableSort';
import { failureColumns, isFailureSortable, windowDays, type DeliveryFailure, type FailureColumn, type FailureSortColumn } from '../domain/pilotMetrics';

export type FailuresView = { table: TableView<DeliveryFailure, FailureSortColumn>; unlisted: number; timeZone: string };

/** Every failed or bounced message of the window with its reason (exit gate 4, MDV-P1-033). No patient, address or message text. */
export default function DeliveryFailures({ table, unlisted, timeZone }: FailuresView) {
  const { t, formatNumber, formatDate, formatTime } = useI18n();
  const col = (c: FailureColumn) => t(`pilotMetrics.failures.col.${c}`);
  // A code without its own wording is still shown: the report must give the reason, not only "provider error".
  const reason = (code: string | null) => {
    const key = codeKey(code);
    if (key === null) return t('pilotMetrics.failures.noReason');
    return key === 'other' ? <>{t('message.code.other')}{' · '}<bdi dir="ltr">{code}</bdi></> : t(`message.code.${key}`);
  };

  return (
    <Card title={t('pilotMetrics.failures.title')} intro={t('pilotMetrics.failures.intro', { days: formatNumber(windowDays) })}>
      <TableState state={table.rows.length === 0 ? 'empty' : 'ready'} messages={{ loading: '', error: '', empty: t('pilotMetrics.failures.empty') }}>
        <Table label={t('pilotMetrics.failures.tableLabel')} stacked status={table.status}>
          <TableHeader>
            <TableRow>
              {failureColumns.map(c => (
                <TableHead key={c} scope="col" {...(isFailureSortable(c) && { sort: table.sortOf(c), onSort: () => table.onSort(c) })}>{col(c)}</TableHead>
              ))}
            </TableRow>
          </TableHeader>
          <TableBody>
            {table.rows.map(f => (
              <TableRow key={f.id}>
                <TableHead scope="row">{`${formatDate(new Date(f.updatedAt), timeZone)}, ${formatTime(new Date(f.updatedAt), timeZone)}`}</TableHead>
                <TableCell label={col('kind')}>{t(`message.kind.${f.kind}`)}</TableCell>
                <TableCell label={col('channel')}>{t(`message.channel.${f.channel}`)}</TableCell>
                <TableCell label={col('status')}>{t(`message.status.${f.status}`)}</TableCell>
                <TableCell label={col('reason')}>{reason(f.failureCode)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </TableState>
      <TablePagination page={table.page} pageCount={table.pageCount} onPage={table.onPage} />
      {unlisted > 0 && <p>{t('pilotMetrics.failures.unlisted', { count: formatNumber(unlisted) })}</p>}
    </Card>
  );
}
