import { Injectable } from '@angular/core';
import { environment } from '../../environments/environment';

export interface ChatSource {
  slug: string;
  title: string;
  score: number;
}

export type ChatEvent =
  | { type: 'delta'; text: string }
  | { type: 'sources'; sources: ChatSource[] }
  | { type: 'error'; message: string };

@Injectable({ providedIn: 'root' })
export class ChatService {
  async *streamChat(question: string, signal?: AbortSignal): AsyncGenerator<ChatEvent> {
    const response = await fetch(`${environment.apiUrl}/chat`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ question }),
      signal
    });

    if (!response.ok || !response.body) {
      throw new Error(`Sohbet isteği başarısız oldu (${response.status}).`);
    }

    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';

    while (true) {
      const { done, value } = await reader.read();
      if (done) {
        break;
      }
      buffer += decoder.decode(value, { stream: true });

      let separatorIndex: number;
      while ((separatorIndex = buffer.indexOf('\n\n')) !== -1) {
        const rawEvent = buffer.slice(0, separatorIndex);
        buffer = buffer.slice(separatorIndex + 2);
        const event = this.parseEvent(rawEvent);
        if (event) {
          yield event;
        }
      }
    }
  }

  private parseEvent(raw: string): ChatEvent | null {
    let eventName = '';
    let data = '';
    for (const line of raw.split('\n')) {
      if (line.startsWith('event: ')) {
        eventName = line.slice('event: '.length);
      } else if (line.startsWith('data: ')) {
        data = line.slice('data: '.length);
      }
    }

    if (!eventName || !data) {
      return null;
    }

    const parsed = JSON.parse(data);
    switch (eventName) {
      case 'delta':
        return { type: 'delta', text: parsed.text };
      case 'sources':
        return { type: 'sources', sources: parsed.sources };
      case 'error':
        return { type: 'error', message: parsed.message };
      default:
        return null;
    }
  }
}
