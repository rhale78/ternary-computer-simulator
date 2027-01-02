import { Button, Choice, Dialog, Slider, Toggle } from '../design';
import { GatewaySettings } from '../gateway/GatewaySign';
import { SerialCable } from '../link/SerialCable';
import { NetworkPlug } from '../network/NetworkPlug';
import { openSavedMoments } from '../snapshots/open';
import { IN_PAGE } from '../local/mode';
import { askAgain } from './consent';
import { changeSettings, useSettings } from './settings';

export function SettingsDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const settings = useSettings();
  return (
    <Dialog open={open} onClose={onClose} title="Settings">
      <div className="settings">
        <h3>Numbers</h3>
        <Choice
          label="Notation"
          value={settings.numberFormat}
          onChange={(numberFormat) => changeSettings({ numberFormat })}
          options={[
            { value: 'decimal', label: 'Decimal', tip: '42' },
            { value: 'trits', label: 'Trits', tip: '+---0' },
            { value: 'base27', label: 'Base 27', tip: '2V, three trits per digit' },
          ]}
        />
        <p className="help">Used where a view has no choice of its own. A tooltip always shows all three.</p>

        <h3>Drawings</h3>
        <span aria-hidden>Mouse wheel</span>
        <Choice
          label="Mouse wheel over a drawing"
          value={settings.wheel}
          onChange={(wheel) => changeSettings({ wheel })}
          options={[
            { value: 'zoom', label: 'Zooms', tip: 'Closer or farther, toward the pointer' },
            { value: 'scroll', label: 'Scrolls', tip: 'Up and down, and sideways on a touchpad' },
          ]}
        />
        <p className="help">For the circuits, the processor and the lab. In both cases Shift and the wheel move sideways, and Ctrl and the wheel zoom.</p>

        <h3>TernDOS screen</h3>
        <span aria-hidden>Size of the picture</span>
        <Choice
          label="Size of the picture"
          value={settings.scaling}
          onChange={(scaling) => changeSettings({ scaling })}
          options={[
            { value: 'auto', label: 'Automatic', tip: 'Whole pixels when they fill the pane well' },
            { value: 'whole', label: 'Whole pixels', tip: 'Sharpest: every pixel gets the same size' },
            { value: 'fill', label: 'Fill the pane', tip: 'Largest: pixel borders may be slightly soft' },
          ]}
        />
        <Toggle label="Picture tube" help="Scan lines, glow and darker corners, as on a monitor of the time." checked={settings.tube} onChange={(tube) => changeSettings({ tube })} />

        <h3>Sound</h3>
        <Toggle label="Play the three voices" checked={settings.sound} onChange={(sound) => changeSettings({ sound })} />
        <span aria-hidden>Volume</span>
        <Slider
          label="Volume"
          min={0}
          max={100}
          value={Math.round(settings.volume * 100)}
          valueText={`${Math.round(settings.volume * 100)} percent`}
          onChange={(volume) => changeSettings({ volume: volume / 100 })}
        />

        {!IN_PAGE && (
          <>
            <SerialCable />
            <NetworkPlug />
            <GatewaySettings onOpen={onClose} />
          </>
        )}

        <h3>Saved moments</h3>
        <p className="help">Keep the whole computer as it is now, and come back to it later. The bookmark beside Reset opens them too.</p>
        <Button
          size="s"
          onClick={() => {
            onClose();
            openSavedMoments();
          }}
        >
          Open saved moments
        </Button>

        <h3>Privacy</h3>
        <p className="help">Settings, layout and lesson progress stay on this computer because you asked for them{IN_PAGE && ', and so does what you write to drive C'}. Reports about speed and errors need your consent.</p>
        <Button
          size="s"
          onClick={() => {
            onClose();
            askAgain();
          }}
        >
          Change the privacy choice
        </Button>
      </div>
    </Dialog>
  );
}
