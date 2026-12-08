// Draws every Mermaid diagram in the Markdown files named, the way Theseus draws them: in Microsoft Edge, headless and
// offline, with the copy of Mermaid in tools/diagrams. Prints one line per diagram.
// Run by the writing skills, or directly: node <plugin>/plugin/scripts/diagrams.js <file.md> [<file.md> ...]
// Exit code 0 when every diagram draws, 1 when one does not, 2 when they cannot be drawn on this machine.

const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const assets = path.resolve(__dirname, '..', '..', 'tools', 'diagrams');

function diagramsIn(file) {
    const lines = fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n').split('\n');
    const found = [];
    for (let index = 0; index < lines.length; index++) {
        const fence = /^\s*(```|~~~)\s*mermaid\s*$/i.exec(lines[index]);
        if (!fence) {
            continue;
        }
        const line = index + 1;
        const body = [];
        for (index++; index < lines.length && !lines[index].trimStart().startsWith(fence[1]); index++) {
            body.push(lines[index]);
        }
        found.push({ file, line, text: body.join('\n') });
    }
    return found;
}

function edge() {
    for (const hive of ['HKLM', 'HKCU']) {
        const query = spawnSync('reg', ['query', `${hive}\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\msedge.exe`, '/ve'],
            { encoding: 'utf8' });
        const match = /REG_SZ\s+(.+)$/m.exec(query.stdout || '');
        if (match && fs.existsSync(match[1].trim().replace(/^"|"$/g, ''))) {
            return match[1].trim().replace(/^"|"$/g, '');
        }
    }
    return null;
}

function draw(diagrams, msedge) {
    const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'theseus-diagrams-'));
    try {
        fs.copyFileSync(path.join(assets, 'mermaid.min.js'), path.join(folder, 'mermaid.min.js'));
        fs.copyFileSync(path.join(assets, 'draw.js'), path.join(folder, 'draw.js'));
        const request = JSON.stringify({ theme: 'default', themeVariables: {}, scale: 1, diagrams: diagrams.map(each => each.text) })
            .replace(/</g, '\\u003c').replace(/>/g, '\\u003e').replace(/&/g, '\\u0026');
        const page = path.join(folder, 'page.html');
        fs.writeFileSync(page, fs.readFileSync(path.join(assets, 'page.html'), 'utf8').replace('{{REQUEST}}', () => request));
        const run = spawnSync(msedge, ['--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
            '--disable-background-networking', '--disable-component-update', '--disable-extensions', '--disable-default-apps',
            '--host-resolver-rules=MAP * ~NOTFOUND', '--proxy-server=127.0.0.1:9', '--proxy-bypass-list=<-loopback>',
            `--user-data-dir=${path.join(folder, 'profile')}`, '--allow-file-access-from-files', '--virtual-time-budget=30000', '--dump-dom',
            'file:///' + page.replace(/\\/g, '/')], { encoding: 'utf8', maxBuffer: 512 * 1024 * 1024, timeout: 120000 });
        const result = /THESEUS-DIAGRAMS:([A-Za-z0-9+/=]*):END/.exec(run.stdout || '');
        return result ? JSON.parse(Buffer.from(result[1], 'base64').toString('utf8')) : null;
    } finally {
        try {
            fs.rmSync(folder, { recursive: true, force: true });
        } catch {
            // Edge may still hold its profile for a moment; the temporary folder is the system's to clear.
        }
    }
}

const files = process.argv.slice(2);
if (files.length === 0) {
    console.log('Name the Markdown files whose diagrams to draw.');
    process.exit(2);
}

const diagrams = files.flatMap(diagramsIn);
if (diagrams.length === 0) {
    console.log('No Mermaid diagrams found.');
    process.exit(0);
}

const msedge = edge();
if (!msedge) {
    console.log('Microsoft Edge is not installed, so the diagrams cannot be drawn here.');
    process.exit(2);
}

const drawn = draw(diagrams, msedge);
if (!drawn || drawn.length !== diagrams.length) {
    console.log('Edge finished without drawing the diagrams.');
    process.exit(2);
}

let broken = 0;
diagrams.forEach((diagram, index) => {
    const where = `${diagram.file}:${diagram.line}`;
    if (drawn[index].error) {
        broken++;
        console.log(`${where} does not draw: ${drawn[index].error.split('\n').filter(line => line.trim()).join(' | ')}`);
    } else {
        console.log(`${where} draws`);
    }
});
process.exit(broken > 0 ? 1 : 0);
