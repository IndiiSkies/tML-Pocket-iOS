"""Private Preview development JIT bridge. JSON lines over stdin/stdout."""
import argparse
import json
import os
from pathlib import Path
import plistlib
import pty
import queue
import re
import select
import shlex
import signal
import subprocess
import sys
import tempfile
import threading
import time
import zipfile
from urllib.parse import unquote, urlsplit

BUNDLE = 'com.ral.tmlpocketios'
DEVELOPMENT_BUNDLES = {BUNDLE, 'com.ralaunch.tmltest'}
ANSI = re.compile(r'\x1b\[[0-?]*[ -/]*[@-~]')


def emit(kind, **fields):
    print(json.dumps(dict(event=kind, **fields)), flush=True)


def coredevice(arguments):
    with tempfile.TemporaryDirectory(prefix='preview-dev-jit-') as folder:
        output = Path(folder) / 'result.json'
        command = ['/usr/bin/xcrun', 'devicectl', '--quiet', '--timeout', '45', '--json-output', str(output)] + arguments
        result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=55)
        if result.returncode:
            raise RuntimeError(result.stdout.strip() or 'CoreDevice command failed. Check USB, unlock the phone, and enable Developer Mode.')
        return json.loads(output.read_text())['result']


def devices():
    result = coredevice(['list', 'devices'])
    found = []
    for device in result.get('devices', []):
        hardware = device.get('hardwareProperties', {})
        connection = device.get('connectionProperties', {})
        properties = device.get('deviceProperties', {})
        if hardware.get('platform') != 'iOS' or hardware.get('reality') != 'physical':
            continue
        found.append(dict(id=device['identifier'], name=properties.get('name', 'iOS device'),
                          model=hardware.get('marketingName', ''), transport=connection.get('transportType', 'unknown'),
                          developer=properties.get('developerModeStatus') == 'enabled',
                          connected=connection.get('tunnelState') == 'connected'))
    found.sort(key=lambda item: (item['transport'] != 'wired', not item['connected'], item['name']))
    emit('devices', devices=found)


def validate_info(info):
    if info.get('CFBundleIdentifier') not in DEVELOPMENT_BUNDLES:
        raise ValueError('Select a private TMLPocket or legacy Preview development build.')
    executable = info.get('CFBundleExecutable', '')
    if not executable or Path(executable).name != executable or executable in ('.', '..'):
        raise ValueError('Invalid development executable name.')
    return executable


def installed_bundle(device, info):
    requested = info['CFBundleIdentifier']
    apps = coredevice(['device', 'info', 'apps', '--device', device]).get('apps', [])
    installed = {app.get('bundleIdentifier') for app in apps}
    if requested in installed:
        return requested
    # Preview was renamed without changing the native executable name.
    alternate = BUNDLE if requested != BUNDLE else 'com.ralaunch.tmltest'
    if alternate in installed:
        emit('log', text=f'{requested} is not installed; targeting renamed development app {alternate}. Select matching app/IPA symbols for this installed build.')
        return alternate
    raise ValueError('Neither TMLPocket nor legacy Preview is installed on this device. Install the development app first.')


def app_pid(device, bundle, executable):
    apps = coredevice(['device', 'info', 'apps', '--device', device]).get('apps', [])
    app = next((row for row in apps if row.get('bundleIdentifier') == bundle), {})
    if not app.get('url'):
        return None
    path = unquote(urlsplit(app['url']).path).rstrip('/') + '/' + executable
    processes = coredevice(['device', 'info', 'processes', '--device', device])
    for row in processes.get('runningProcesses', []):
        executable_url = row.get('executable', '')
        if isinstance(executable_url, str) and unquote(urlsplit(executable_url).path) == path:
            return int(row['processIdentifier'])
    return None


def launch_pid(device, bundle, executable, game_test):
    if not game_test:
        pid = app_pid(device, bundle, executable)
        if pid is not None:
            emit('log', text=f'Attaching to running TMLPocket process {pid}.')
            return pid
    launch = ['device', 'process', 'launch', '--device', device, '--start-stopped', bundle]
    if game_test:
        launch += ['--', '--ral-coreclr-game-test']
    try:
        return int(coredevice(launch)['process']['processIdentifier'])
    except RuntimeError as error:
        if game_test or not re.search(r'CoreDeviceError error 10004\b', str(error)):
            raise
        for _ in range(3):
            pid = app_pid(device, bundle, executable)
            if pid is not None:
                emit('log', text=f'Recovered TMLPocket process {pid} from CoreDevice.')
                return pid
            time.sleep(0.35)
        raise RuntimeError('CoreDevice could not find TMLPocket after launch. Open it on the unlocked iPhone and retry Enable Dev JIT.') from error


def prepare_app(source, temporary):
    source = Path(source).resolve()
    if source.suffix.lower() == '.ipa':
        with zipfile.ZipFile(source) as archive:
            names = [name for name in archive.namelist() if re.fullmatch(r'Payload/[^/]+\.app/Info\.plist', name)]
            if len(names) != 1:
                raise ValueError('The IPA must contain one application.')
            info = plistlib.loads(archive.read(names[0]))
            executable = validate_info(info)
            prefix = names[0][:-len('Info.plist')]
            app = Path(temporary) / 'Preview.app'
            for relative in ['Info.plist', executable, 'Frameworks/CoreCLR/libcoreclr.dylib']:
                member = archive.getinfo(prefix + relative)
                if member.file_size > 150 * 1024 * 1024:
                    raise ValueError('Unexpectedly large development symbol file.')
                destination = app / relative
                destination.parent.mkdir(parents=True, exist_ok=True)
                destination.write_bytes(archive.read(member))
    else:
        app = source
        info = plistlib.loads((app / 'Info.plist').read_bytes())
        executable = validate_info(info)
    if not (app / executable).is_file() or not (app / 'Frameworks/CoreCLR/libcoreclr.dylib').is_file():
        raise ValueError('This app does not include the experimental CoreCLR backend.')
    return app, executable, info


class SessionParser:
    """Continue only after CoreDevice finishes its asynchronous attachment."""
    def __init__(self):
        self.buffer = ''
        self.attached = False
        self.resumed = False
        self.last_stop = 0

    def feed(self, value):
        self.buffer = (self.buffer + ANSI.sub('', value))[-48000:]
        events = []
        if not self.attached and re.search(r'Target \d+: .* stopped\.', self.buffer):
            self.attached = True
            events.append('attach_complete')
            self.buffer = ''
        if self.attached and not self.resumed and re.search(r'Process \d+ resuming', self.buffer):
            self.resumed = True
            events.append('connected')
        if 'RAL_COMPANION_PROBE_OK' in self.buffer:
            events.append('ready')
            self.buffer = self.buffer.split('RAL_COMPANION_PROBE_OK')[-1]
        if re.search(r'Process \d+ exited', self.buffer):
            events.append('exited')
            self.buffer = ''
        elif self.resumed and ('stop reason =' in self.buffer or 'authorization failed:' in self.buffer or 'invalid RX allocation' in self.buffer):
            events.append('paused')
            self.buffer = ''
        return events


def session(device, source, game_test=False):
    commands = queue.Queue()
    def read_commands():
        for line in sys.stdin:
            try:
                commands.put(json.loads(line).get('command'))
            except ValueError:
                pass
        commands.put('disconnect')
    threading.Thread(target=read_commands, daemon=True).start()
    debugger = None
    master = slave = None
    pid = None
    stopping = False
    with tempfile.TemporaryDirectory(prefix='preview-jit-symbols-') as temporary:
        app, executable, info = prepare_app(source, temporary)
        emit('log', text='Using Preview {} ({})'.format(info.get('CFBundleShortVersionString', '?'), info.get('CFBundleVersion', '?')))
        try:
            emit('state', state='connecting', message='Opening Preview and attaching the debugger…')
            # Never terminate an existing game to enable JIT. CoreDevice returns
            # the exact bundle's PID, avoiding guesses based on executable names.
            bundle = installed_bundle(device, info)
            pid = launch_pid(device, bundle, executable, game_test)
            master, slave = pty.openpty()
            helper = Path(__file__).with_name('coreclr_ios_jit.py')
            environment = dict(os.environ, RAL_JIT_COMPANION='1', TERM='dumb', PYTHONDONTWRITEBYTECODE='1')
            debugger = subprocess.Popen(['/usr/bin/xcrun', 'lldb', str(app / executable),
                '-o', 'command script import ' + shlex.quote(str(helper)),
                '-o', 'device select ' + shlex.quote(device),
                '-o', 'device process attach -p ' + str(pid)],
                stdin=slave, stdout=slave, stderr=slave, env=environment, start_new_session=True)
            os.close(slave)
            slave = None
            parser = SessionParser()
            started = time.monotonic()
            ready_reported = False
            line_buffer = ''
            last_data = ''
            while debugger.poll() is None:
                while not commands.empty():
                    action = commands.get()
                    if action in ('disconnect', 'stop'):
                        stopping = True
                        emit('state', state='stopping', message='Detaching the debugger from TMLPocket…')
                        break
                    elif action == 'resume' and parser.attached:
                        os.write(master, b'continue\n')
                        ready_reported = False
                        emit('state', state='connected', message='Resuming the development test. The iOS memory limit is unchanged.')
                if stopping:
                    break
                if not parser.attached and time.monotonic() - started > 70:
                    raise RuntimeError('Debugger attachment timed out. Unlock the phone and check Developer Mode and the development signature.')
                readable, _, _ = select.select([master], [], [], 0.25)
                if not readable:
                    continue
                try:
                    data = os.read(master, 65536).decode('utf-8', errors='replace')
                except OSError:
                    break
                if not data:
                    break
                last_data = (last_data + data)[-8000:]
                line_buffer += ANSI.sub('', data).replace('\r', '')
                while '\n' in line_buffer:
                    line, line_buffer = line_buffer.split('\n', 1)
                    if line.strip():
                        emit('log', text=line)
                for event in parser.feed(data):
                    if event == 'attach_complete':
                        # This runs after the full attachment stop, never as an
                        # LLDB -o continue that can race CoreDevice setup.
                        os.write(master, b'continue\n')
                    elif event == 'connected':
                        emit('state', state='connected', message='Debugger connected. Waiting for the launcher’s JIT check…')
                    elif event == 'ready':
                        if not ready_reported:
                            emit('state', state='ready', message='JIT enabled. Select JIT in Preview, then play. Keep this app open.')
                            ready_reported = True
                    elif event == 'paused':
                        ready_reported = False
                        emit('state', state='paused', message='The debugger paused the app. Check the stop reason in the log; memory warnings and authorization failures need attention. Resume only if you want to continue this test.')
                    elif event == 'exited':
                        emit('state', state='ended', message='Preview stopped. Enable JIT again after reopening it.')
                        os.write(master, b'quit\n')
                if any(token in last_data for token in ['attach failed', 'failed to attach', 'error: attach', 'Failed to attach']):
                    raise RuntimeError('Couldn’t attach to Preview. Use the matching development build, enable Developer Mode, and unlock the phone. See the session log.')
            if not parser.attached and not stopping:
                raise RuntimeError('Debugger exited before attaching. Check the selected build and session log.')
        finally:
            if debugger and debugger.poll() is None:
                try:
                    # Detach before exiting LLDB. Exiting while it owns the
                    # target can kill or leave the remote process suspended.
                    if master is not None:
                        os.write(master, b'process detach --keep-stopped false\nquit\n')
                    debugger.wait(timeout=8)
                except (OSError, subprocess.TimeoutExpired):
                    if debugger.poll() is None:
                        try:
                            os.killpg(debugger.pid, signal.SIGTERM)
                        except ProcessLookupError:
                            pass
            # A failed attach must never leave the launcher suspended and black.
            if pid is not None:
                try:
                    coredevice(['device', 'process', 'resume', '--device', device, '--pid', str(pid)])
                except Exception:
                    pass
            if master is not None:
                os.close(master)
            if slave is not None:
                os.close(slave)
    emit('state', state='ended', message='Development JIT session ended. Reconnect before starting another JIT game.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=['devices', 'session'])
    parser.add_argument('--device')
    parser.add_argument('--app')
    parser.add_argument('--game-test', action='store_true', help='Launch the selected prepared game for a development test')
    args = parser.parse_args()
    if args.mode == 'devices':
        devices()
    elif not args.device or not args.app:
        parser.error('session requires --device and --app')
    else:
        session(args.device, args.app, args.game_test)


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        emit('state', state='error', message=str(error))
        sys.exit(1)
