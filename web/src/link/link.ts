import { useCallback, useEffect, useState } from 'react';
import { api } from '../net/api';

export type LinkKind = 'none' | 'loopback' | 'cable';

/** GET and PUT /api/link, see docs/spec/06-web.md. */
export interface LinkStatus {
  /** What was chosen here. The other side may have plugged a cable in all the same. */
  kind: LinkKind;
  port: number | null;
  state: 'none' | 'loopback' | 'connecting' | 'connected';
  /** The port at the other end, when connected. */
  partner: number | null;
  ownPort: number;
  sent: number;
  received: number;
  errors: number;
  note: string | null;
}

export type LinkChoice = { kind: 'none' | 'loopback' } | { kind: 'cable'; port: number };

const REFRESH = 1000;

export function describeLink(link: LinkStatus): string {
  switch (link.state) {
    case 'connected':
      return `Connected to port ${link.partner}${link.kind === 'cable' ? '' : ', which plugged the cable in'}.`;
    case 'connecting':
      return link.note ? `${link.note} It is called again every few seconds.` : `Calling port ${link.port}.`;
    case 'loopback':
      return 'What this computer sends comes back to it.';
    case 'none':
      return link.note ? `Nothing is plugged in. ${link.note}` : 'Nothing is plugged in.';
  }
}

export function countText(link: LinkStatus): string {
  const number = (value: number): string => value.toLocaleString('en');
  const errors = link.errors > 0 ? `, ${number(link.errors)} lost or damaged` : '';
  return `${number(link.sent)} character${link.sent === 1 ? '' : 's'} sent, ${number(link.received)} received${errors}`;
}

/** What is plugged in, refreshed while somebody looks. */
export function useLink(): { link: LinkStatus | null; problem: string | null; choose: (choice: LinkChoice) => void } {
  const [link, setLink] = useState<LinkStatus | null>(null);
  const [problem, setProblem] = useState<string | null>(null);

  useEffect(() => {
    let gone = false;
    const refresh = (): void => {
      api.get<LinkStatus>('/link').then(
        (now) => {
          if (!gone) {
            setLink(now);
          }
        },
        // The page says elsewhere that the server is gone.
        () => undefined,
      );
    };
    refresh();
    const timer = setInterval(refresh, REFRESH);
    return () => {
      gone = true;
      clearInterval(timer);
    };
  }, []);

  const choose = useCallback((choice: LinkChoice): void => {
    api.put<LinkStatus>('/link', choice).then(
      (now) => {
        setProblem(null);
        setLink(now);
      },
      (error: unknown) => setProblem(error instanceof Error ? error.message : String(error)),
    );
  }, []);

  return { link, problem, choose };
}
