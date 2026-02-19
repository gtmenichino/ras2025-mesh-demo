import { useEffect, useRef } from 'react';
import type { ConsoleMessage } from '../types';

interface Props {
  messages: ConsoleMessage[];
}

export function ConsolePanel({ messages }: Props) {
  const bottomRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    bottomRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [messages]);

  return (
    <div
      style={{
        height: 200,
        backgroundColor: '#1e1e1e',
        color: '#d4d4d4',
        fontFamily: 'Consolas, monospace',
        fontSize: 13,
        padding: 8,
        overflowY: 'auto',
        borderTop: '1px solid #333',
      }}
    >
      {messages.map((msg) => (
        <div key={msg.id} style={{ marginBottom: 2 }}>
          <span style={{ color: '#888' }}>
            [{msg.timestamp.toLocaleTimeString()}]
          </span>{' '}
          <span
            style={{
              color:
                msg.level === 'error'
                  ? '#f44'
                  : msg.level === 'success'
                    ? '#4c4'
                    : msg.level === 'progress'
                      ? '#4af'
                      : '#d4d4d4',
            }}
          >
            {msg.text}
          </span>
        </div>
      ))}
      <div ref={bottomRef} />
    </div>
  );
}
