import { useEffect, useRef, useState } from 'react';
import * as signalR from '@microsoft/signalr';

export function useSignalR(onProgress: (msg: string) => void, onError: (msg: string) => void) {
  const isStaticSite = import.meta.env.VITE_STATIC_SITE === 'true';
  const [connectionId, setConnectionId] = useState<string | null>(null);
  const connectionRef = useRef<signalR.HubConnection | null>(null);

  useEffect(() => {
    if (isStaticSite) return; // No server to connect to on static hosting

    let disposed = false;

    const connection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/mesh')
      .withAutomaticReconnect()
      .build();

    connection.on('ReceiveProgress', (message: string) => {
      onProgress(message);
    });

    connection.on('MeshError', (message: string) => {
      onError(message);
    });

    connection
      .start()
      .then(() => {
        if (!disposed) setConnectionId(connection.connectionId);
      })
      .catch((err) => {
        if (disposed) return; // Ignore errors from strict-mode teardown
        console.error('SignalR connection failed:', err);
        onError('Failed to connect to server.');
      });

    connectionRef.current = connection;

    return () => {
      disposed = true;
      connection.stop();
    };
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  return { connectionId };
}
