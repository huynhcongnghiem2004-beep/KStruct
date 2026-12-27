'use strict';
const fs = require('fs');
const path = require('path');
const home = process.env.USERPROFILE;
const data = path.join(home, 'AppData', 'Local', 'Claude-Data');
const roaming = process.env.APPDATA;
const folders = ['claude_pzs8sxrjxfjjc','anthropicpbc.claude_fnn82j28hfe8t'].map(n => path.join(data,n));
folders.push(path.join(roaming,'Claude'));
const config = folders.map(d => path.join(d,'claude_desktop_config.json')).find(p => fs.existsSync(p));
if (!config) throw Error('Open Claude Desktop once, then retry.');
const proxy = path.join(roaming,'KStruct','McpServer','revit-mcp-server.js');
if (!fs.statSync(proxy).isFile()) throw Error('KStruct MCP proxy missing.');
const raw = fs.readFileSync(config,'utf8');
const prev = JSON.parse(raw.replace(/^\uFEFF/,''));
const obj = v => v && typeof v === 'object' && !Array.isArray(v);
if (!obj(prev) || (prev.mcpServers !== undefined && !obj(prev.mcpServers))) throw Error('Invalid Claude config. No changes.');
const servers = prev.mcpServers || {};
const old = servers.revit;
if (old && (!Array.isArray(old.args) || old.args.length !== 1 || old.args[0] !== proxy))
    throw Error('Another MCP server already uses the name revit. No changes.');
const target = { ...old, command:process.execPath, args:[proxy],
    env:{ ...old?.env, REVIT_MCP_HOST:'127.0.0.1', REVIT_MCP_PORT:'9878' } };
const check = process.argv.includes('--check');
if (JSON.stringify(old) === JSON.stringify(target)) {
    console.log('OK ' + config);
} else if (check) {
    console.log('SETUP ' + config);
    process.exitCode=2;
} else {
    // Insert the entry without reserializing unrelated preferences or large numeric IDs.
    const next = { ...prev, mcpServers:{ ...servers, revit:target } };
    const body = prev.mcpServers === undefined
        ? raw.replace(/\}\s*$/, (Object.keys(prev).length ? ',' : '') + '\n  "mcpServers": ' + JSON.stringify(next.mcpServers) + '\n}\n')
        : JSON.stringify(next,null,2)+'\n';
    const parsed = JSON.parse(body.replace(/^\uFEFF/,''));
    if (JSON.stringify(parsed) !== JSON.stringify(next)) throw Error('Config validation failed.');
    const backup=config+'.bak-'+Date.now(), tmp=backup+'.tmp';
    fs.copyFileSync(config,backup,fs.constants.COPYFILE_EXCL);
    fs.writeFileSync(tmp,body,{flag:'wx',encoding:'utf8'});
    if (fs.readFileSync(config,'utf8') !== raw) throw Error('Claude config changed. Retry.');
    fs.renameSync(tmp,config);
    console.log('INSTALLED '+config+'\nBACKUP '+backup);
}
