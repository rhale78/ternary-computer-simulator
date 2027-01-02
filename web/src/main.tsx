import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@fontsource-variable/saira/wdth.css';
import '@fontsource-variable/red-hat-mono';
import './design/tokens.css';
import './design/base.css';
import { App } from './app/App';
import { startConsent } from './app/consent';
import { IN_PAGE } from './local/mode';
import { connection } from './net/client';

startConsent();
if (IN_PAGE) {
  void import('./local/machine').then(({ openMachine }) => connection.connect(openMachine));
} else {
  connection.connect();
}

const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <App />
    </StrictMode>,
  );
}
