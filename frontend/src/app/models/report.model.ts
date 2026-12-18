export type ReportType = 'DailySummary' | 'WeeklySummary';
export type ReportStatus = 'Pending' | 'Processing' | 'Completed' | 'Failed';

export interface ReportResponse {
  id: number;
  reportType: ReportType;
  status: ReportStatus;
  requestedAtUtc: string;
  startedAtUtc: string | null;
  completedAtUtc: string | null;
  attemptCount: number;
  simulateFailuresBeforeSuccess: number;
  resultSummary: string | null;
  errorMessage: string | null;
  triggeredByRecurringJob: boolean;
}

export interface CreateReportRequest {
  reportType: ReportType;
  simulateFailuresBeforeSuccess: number;
}
