import { Component } from '@angular/core';
import { ReportsDashboard } from './reports-dashboard/reports-dashboard';

@Component({
  selector: 'app-root',
  imports: [ReportsDashboard],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {}
