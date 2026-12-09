#!/usr/bin/env node
/**
 * blender_lab_mcp.mjs - Zero-dependency MCP stdio server for Blender Lab's official MCP add-on (5.1+).
 * Connects to Blender's documented local TCP bridge (default localhost:9876, null-byte-delimited JSON).
 */
import net from 'node:net';
import readline from 'node:readline';

const HOST = process.env.BLENDER_MCP_HOST || '127.0.0.1';
const PORT = parseInt(process.env.BLENDER_MCP_PORT || '9876', 10);

function sendToBlender(code, strictJson = false, timeoutMs = 30000) {
  return new Promise((resolve, reject) => {
    const sock = net.createConnection({ host: HOST, port: PORT });
    let chunks = [];
    let settled = false;

    const timer = setTimeout(() => {
      if (!settled) {
        settled = true;
        sock.destroy();
        reject(new Error(`Timeout waiting for Blender MCP server at ${HOST}:${PORT}`));
      }
    }, timeoutMs);

    sock.on('connect', () => {
      const payload = JSON.stringify({ type: 'execute', code, strict_json: strictJson }) + '\0';
      sock.write(payload, 'utf8');
    });

    sock.on('data', (buf) => {
      chunks.push(buf);
      const joined = Buffer.concat(chunks);
      const nul = joined.indexOf(0);
      if (nul !== -1 && !settled) {
        settled = true;
        clearTimeout(timer);
        sock.end();
        try {
          const text = joined.subarray(0, nul).toString('utf8');
          resolve(JSON.parse(text));
        } catch (err) {
          reject(new Error(`Invalid JSON from Blender: ${err.message}`));
        }
      }
    });

    sock.on('error', (err) => {
      if (!settled) {
        settled = true;
        clearTimeout(timer);
        reject(new Error(`Cannot connect to Blender MCP at ${HOST}:${PORT}: ${err.message}`));
      }
    });

    sock.on('close', () => {
      if (!settled) {
        settled = true;
        clearTimeout(timer);
        reject(new Error('Connection closed by Blender before response completed'));
      }
    });
  });
}

const TOOLS = [
  {
    name: 'blender_execute',
    description: 'Execute Python code inside the live running Blender window via Blender Lab MCP. Assign a dict to `result` to return structured data.',
    inputSchema: {
      type: 'object',
      properties: {
        code: { type: 'string', description: 'Python code to run in Blender. Assign dict to `result`.' }
      },
      required: ['code']
    }
  },
  {
    name: 'blender_get_scene',
    description: 'Get summary of the current Blender scene: active file, objects, armatures, actions, and current frame.',
    inputSchema: { type: 'object', properties: {} }
  },
  {
    name: 'blender_open_blend',
    description: 'Open a .blend file inside the currently running Blender window.',
    inputSchema: {
      type: 'object',
      properties: {
        filepath: { type: 'string', description: 'Absolute path to the .blend file.' }
      },
      required: ['filepath']
    }
  },
  {
    name: 'blender_set_action',
    description: 'Switch the active animation Action on an Armature and optionally start playback in the live Blender viewport.',
    inputSchema: {
      type: 'object',
      properties: {
        armature: { type: 'string', description: 'Armature object name (e.g. Ronin_Armature).' },
        action: { type: 'string', description: 'Action name (e.g. Ronin_Run, Ronin_Jab1).' },
        play: { type: 'boolean', description: 'Whether to start timeline animation playback.' }
      },
      required: ['armature', 'action']
    }
  }
];

async function callTool(name, args = {}) {
  if (name === 'blender_execute') {
    return await sendToBlender(String(args.code || ''), false);
  }
  if (name === 'blender_get_scene') {
    const code = `
import bpy
sc = bpy.context.scene
result = {
    "blend_file": bpy.data.filepath,
    "blender_version": list(bpy.app.version),
    "scene": sc.name,
    "frame_current": sc.frame_current,
    "frame_range": [sc.frame_start, sc.frame_end],
    "objects": [{"name": o.name, "type": o.type} for o in sc.objects],
    "actions": [a.name for a in bpy.data.actions],
}
`;
    return await sendToBlender(code, true);
  }
  if (name === 'blender_open_blend') {
    const fp = JSON.stringify(String(args.filepath || ''));
    const code = `
import bpy
path = ${fp}
bpy.ops.wm.open_mainfile(filepath=path)
result = {"opened": bpy.data.filepath, "objects": [o.name for o in bpy.context.scene.objects]}
`;
    return await sendToBlender(code, true);
  }
  if (name === 'blender_set_action') {
    const armName = JSON.stringify(String(args.armature || ''));
    const actName = JSON.stringify(String(args.action || ''));
    const doPlay = args.play ? 'True' : 'False';
    const code = `
import bpy
arm = bpy.data.objects.get(${armName})
act = bpy.data.actions.get(${actName})
if arm is None:
    raise RuntimeError("Armature not found: " + ${armName})
if act is None:
    raise RuntimeError("Action not found: " + ${actName})
ad = arm.animation_data or arm.animation_data_create()
ad.action = act
sc = bpy.context.scene
fr = act.frame_range
sc.frame_start = int(fr[0])
sc.frame_end = max(int(fr[0]) + 1, int(fr[1]))
sc.frame_set(int(fr[0]))
if ${doPlay} and not bpy.context.screen.is_animation_playing:
    bpy.ops.screen.animation_play()
result = {"armature": arm.name, "action": act.name, "frame_range": [sc.frame_start, sc.frame_end]}
`;
    return await sendToBlender(code, true);
  }
  throw new Error(`Unknown tool: ${name}`);
}

function writeMsg(obj) {
  process.stdout.write(JSON.stringify(obj) + '\n');
}

// CLI self-test helper: `node blender_lab_mcp.mjs --test-open <path>`
if (process.argv.includes('--test-scene')) {
  callTool('blender_get_scene').then((r) => {
    console.log(JSON.stringify(r, null, 2));
    process.exit(0);
  }).catch((e) => {
    console.error(e.message);
    process.exit(1);
  });
} else if (process.argv.includes('--open')) {
  const idx = process.argv.indexOf('--open');
  const fp = process.argv[idx + 1];
  callTool('blender_open_blend', { filepath: fp }).then((r) => {
    console.log(JSON.stringify(r, null, 2));
    process.exit(0);
  }).catch((e) => {
    console.error(e.message);
    process.exit(1);
  });
} else {
  // Standard MCP JSON-RPC 2.0 over stdio
  const rl = readline.createInterface({ input: process.stdin, crlfDelay: Infinity });
  rl.on('line', async (line) => {
    const trimmed = line.trim();
    if (!trimmed) return;
    let msg;
    try {
      msg = JSON.parse(trimmed);
    } catch {
      return;
    }
    const { id, method, params } = msg;
    if (method === 'notifications/initialized') return;
    try {
      if (method === 'initialize') {
        writeMsg({
          jsonrpc: '2.0',
          id,
          result: {
            protocolVersion: params?.protocolVersion || '2024-11-05',
            capabilities: { tools: {} },
            serverInfo: { name: 'blender-lab-mcp', version: '1.0.0' }
          }
        });
      } else if (method === 'tools/list') {
        writeMsg({ jsonrpc: '2.0', id, result: { tools: TOOLS } });
      } else if (method === 'tools/call') {
        const res = await callTool(params?.name, params?.arguments || {});
        writeMsg({
          jsonrpc: '2.0',
          id,
          result: {
            content: [{ type: 'text', text: JSON.stringify(res, null, 2) }],
            isError: res?.status === 'error'
          }
        });
      } else if (id !== undefined) {
        writeMsg({ jsonrpc: '2.0', id, error: { code: -32601, message: `Method not found: ${method}` } });
      }
    } catch (err) {
      if (id !== undefined) {
        writeMsg({
          jsonrpc: '2.0',
          id,
          result: {
            content: [{ type: 'text', text: String(err?.message || err) }],
            isError: true
          }
        });
      }
    }
  });
}
