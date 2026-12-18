import { CommonModule } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { interval, startWith, switchMap } from 'rxjs';
import { ReportType, ReportResponse } from '../models/report.model';
import { ReportsService } from '../services/reports.service';

@Component({
  selector: 'app-reports-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './reports-dashboard.html',
  styleUrl: './reports-dashboard.css',
})
export class ReportsDashboard {
  private readonly reportsService = inject(ReportsService);
  private readonly destroyRef = inject(DestroyRef);

  readonly reports = signal<ReportResponse[]>([]);
  readonly creating = signal(false);
  readonly errorMessage = signal<string | null>(null);

  reportType: ReportType = 'DailySummary';
  simulateFailuresBeforeSuccess = 0;

  constructor() {
    // Polls the list every 2 seconds so a report's status visibly moves from Pending to
    // Processing to Completed/Failed without the user refreshing the page - this is the same
    // "watch the background job run" story the Hangfire dashboard (http://localhost:5611/hangfire)
    // tells, just from the application's own point of view.
    interval(2000)
      .pipe(startWith(0), switchMap(() => this.reportsService.getAll()), takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (reports) => this.reports.set(reports),
        error: () => this.errorMessage.set('Could not reach the API. Is it running at ' + 'http://localhost:5611' + '?'),
      });
  }

  createReport(): void {
    this.creating.set(true);
    this.errorMessage.set(null);

    this.reportsService
      .create({ reportType: this.reportType, simulateFailuresBeforeSuccess: this.simulateFailuresBeforeSuccess })
      .subscribe({
        next: () => this.creating.set(false),
        error: () => {
          this.creating.set(false);
          this.errorMessage.set('Could not create the report.');
        },
      });
  }

  statusClass(status: string): string {
    switch (status) {
      case 'Completed':
        return 'status-completed';
      case 'Failed':
        return 'status-failed';
      case 'Processing':
        return 'status-processing';
      default:
        return 'status-pending';
    }
  }
}
