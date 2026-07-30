import { AfterViewInit, ChangeDetectorRef, Component, ElementRef, inject, OnInit, ViewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TuiButton, TuiInput } from '@taiga-ui/core';
import { marked } from 'marked';
import { ChatService, ChatSource } from '../../services/chat.service';

interface ChatMessage {
  role: 'user' | 'assistant';
  text: string;
  sources?: ChatSource[];
  error?: boolean;
}

const STORAGE_KEY = 'devblog-chat-history';

const THINKING_WORDS = [
  'Düşünüyor',
  'Araştırıyor',
  'Yazıları tarıyor',
  'Derliyor',
  'Harmanlıyor',
  'Bağlam kuruyor',
  'Tartıyor',
  'Yanıt oluşturuyor',
];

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
      max-width: 900px;
      margin: 0 auto;
    }
    .chat-messages {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      min-height: 200px;
      max-height: 55vh;
      overflow-y: auto;
    }
    .chat-message {
      box-sizing: border-box;
      border-radius: var(--tui-radius-l);
      padding: 0.75rem 1rem;
    }
    .chat-message.user {
      align-self: flex-end;
      max-width: 75%;
      background: var(--tui-background-accent-1);
      color: var(--tui-text-primary-on-accent-1);
      white-space: pre-wrap;
    }
    .chat-message.assistant {
      align-self: stretch;
      width: 100%;
      background: var(--tui-background-neutral-1);
    }
    .chat-message.error {
      align-self: stretch;
      width: 100%;
      background: var(--tui-status-negative-pale);
      color: var(--tui-status-negative);
      white-space: pre-wrap;
    }
    .markdown-body :first-child {
      margin-top: 0;
    }
    .markdown-body :last-child {
      margin-bottom: 0;
    }
    .markdown-body pre {
      background: var(--tui-background-elevation-1);
      padding: 0.5rem 0.75rem;
      border-radius: var(--tui-radius-m);
      overflow-x: auto;
    }
    .markdown-body code {
      background: var(--tui-background-elevation-1);
      padding: 0.1rem 0.3rem;
      border-radius: var(--tui-radius-s);
      font-size: 0.9em;
    }
    .markdown-body pre code {
      background: none;
      padding: 0;
    }
    .markdown-body ul,
    .markdown-body ol {
      padding-inline-start: 1.25rem;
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
      max-width: 640px;
      width: 100%;
      margin: 0 auto;
    }
    .chat-form tui-textfield {
      flex: 1;
    }
    .thinking {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      color: var(--tui-text-secondary);
    }
    .thinking-word {
      font-size: 0.9rem;
      animation: thinking-fade 1.8s ease-in-out infinite;
    }
    .thinking-dots {
      display: inline-flex;
      gap: 0.2rem;
    }
    .thinking-dots span {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: currentColor;
      animation: thinking-bounce 1s ease-in-out infinite;
    }
    .thinking-dots span:nth-child(2) {
      animation-delay: 0.15s;
    }
    .thinking-dots span:nth-child(3) {
      animation-delay: 0.3s;
    }
    @keyframes thinking-bounce {
      0%, 80%, 100% { opacity: 0.3; transform: translateY(0); }
      40% { opacity: 1; transform: translateY(-3px); }
    }
    @keyframes thinking-fade {
      0%, 100% { opacity: 0.6; }
      50% { opacity: 1; }
    }
  `
})
export class ChatComponent implements OnInit, AfterViewInit {
  private chatService = inject(ChatService);
  private cdr = inject(ChangeDetectorRef);

  @ViewChild('messagesContainer') private messagesContainer?: ElementRef<HTMLElement>;

  question = '';
  messages: ChatMessage[] = [];
  loading = false;
  thinkingWord = THINKING_WORDS[0];

  private abortController?: AbortController;
  private thinkingInterval?: ReturnType<typeof setInterval>;

  ngOnInit() {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (!stored) {
      return;
    }

    try {
      this.messages = JSON.parse(stored);
    } catch {
      localStorage.removeItem(STORAGE_KEY);
    }
  }

  ngAfterViewInit() {
    this.scrollToBottom();
  }

  private scrollToBottom() {
    const el = this.messagesContainer?.nativeElement;
    if (el) {
      el.scrollTop = el.scrollHeight;
    }
  }

  renderMarkdown(text: string): string {
    return marked.parse(text, { async: false, breaks: true }) as string;
  }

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
    this.startThinking();
    this.cdr.detectChanges();
    this.scrollToBottom();

    this.abortController = new AbortController();

    try {
      for await (const event of this.chatService.streamChat(question, this.abortController.signal)) {
        if (event.type === 'delta') {
          if (!assistantMessage.text) {
            this.stopThinking();
          }
          assistantMessage.text += event.text;
        } else if (event.type === 'sources') {
          assistantMessage.sources = event.sources;
        } else if (event.type === 'error') {
          assistantMessage.text = event.message;
          assistantMessage.error = true;
        }
        this.cdr.detectChanges();
        this.scrollToBottom();
      }
    } catch (err) {
      if ((err as Error)?.name !== 'AbortError') {
        assistantMessage.text = 'Bağlantı hatası oluştu.';
        assistantMessage.error = true;
      } else if (!assistantMessage.text) {
        assistantMessage.text = 'Yanıt durduruldu.';
      }
    } finally {
      this.stopThinking();
      this.loading = false;
      this.abortController = undefined;
      this.cdr.detectChanges();
      this.scrollToBottom();
      localStorage.setItem(STORAGE_KEY, JSON.stringify(this.messages));
    }
  }

  stop() {
    this.abortController?.abort();
  }

  private startThinking() {
    let index = 0;
    this.thinkingWord = THINKING_WORDS[index];
    this.thinkingInterval = setInterval(() => {
      index = (index + 1) % THINKING_WORDS.length;
      this.thinkingWord = THINKING_WORDS[index];
      this.cdr.detectChanges();
    }, 1800);
  }

  private stopThinking() {
    if (this.thinkingInterval) {
      clearInterval(this.thinkingInterval);
      this.thinkingInterval = undefined;
    }
  }
}
