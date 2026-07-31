import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';
import { AuthService } from '../../services/auth.service';
import { TuiTextfield, TuiInput, TuiLabel, TuiButton, TuiNotification } from '@taiga-ui/core';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [FormsModule, CommonModule, TuiTextfield, TuiInput, TuiLabel, TuiButton, TuiNotification],
  templateUrl: './login.component.html',
  styles: `
    .login-page {
      max-width: 360px;
      margin: 0 auto;
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
  `
})
export class LoginComponent {
  private authService = inject(AuthService);
  private router = inject(Router);

  username = '';
  password = '';
  error = '';

  login() {
    this.authService.login(this.username, this.password).subscribe({
      next: () => this.router.navigate(['/posts']),
      error: () => (this.error = 'Invalid credentials')
    });
  }
}
