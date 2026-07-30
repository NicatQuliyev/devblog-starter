import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TuiButton, TuiInput } from '@taiga-ui/core';
import { ChatService, ChatSource } from '../../services/chat.service';

interface ChatMessage {
  role: 'user' | 'assistant';
  text: string;
  sources?: ChatSource[];
  error?: boolean;
}

@Component({
  selector: 'app-chat',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, TuiButton, TuiInput],
  templateUrl: './chat.component.html',
  styles: `
    .chat-page {
      display: flex;
      flex-direction: column;
      gap: 1rem;
      max-width: 640px;
      margin: 0 auto;
    }
    .chat-messages {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      min-height: 200px;
    }
    .chat-message {
      border-radius: var(--tui-radius-l);
      padding: 0.75rem 1rem;
      white-space: pre-wrap;
    }
    .chat-message.user {
      align-self: flex-end;
      background: var(--tui-background-accent-1);
      color: var(--tui-text-primary-on-accent-1);
    }
    .chat-message.assistant {
      align-self: flex-start;
      background: var(--tui-background-neutral-1);
    }
    .chat-message.error {
      background: var(--tui-status-negative-pale);
      color: var(--tui-status-negative);
    }
    .chat-sources {
      margin-top: 0.5rem;
      font-size: 0.85rem;
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }
    .chat-form {
      display: flex;
      gap: 0.5rem;
      align-items: flex-end;
    }
    .chat-form tui-textfield {
      flex: 1;
    }
  `
})
export class ChatComponent {
  private chatService = inject(ChatService);
  private cdr = inject(ChangeDetectorRef);

  question = '';
  messages: ChatMessage[] = [];
  loading = false;

  async send() {
    const question = this.question.trim();
    if (!question || this.loading) {
      return;
    }

    this.messages.push({ role: 'user', text: question });
    const assistantMessage: ChatMessage = { role: 'assistant', text: '' };
    this.messages.push(assistantMessage);
    this.question = '';
    this.loading = true;

    try {
      for await (const event of this.chatService.streamChat(question)) {
        if (event.type === 'delta') {
          assistantMessage.text += event.text;
        } else if (event.type === 'sources') {
          assistantMessage.sources = event.sources;
        } else if (event.type === 'error') {
          assistantMessage.text = event.message;
          assistantMessage.error = true;
        }
        this.cdr.detectChanges();
      }
    } catch {
      assistantMessage.text = 'Bağlantı hatası oluştu.';
      assistantMessage.error = true;
    } finally {
      this.loading = false;
      this.cdr.detectChanges();
    }
  }
}
