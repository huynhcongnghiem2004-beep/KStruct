#!/usr/bin/env node
/**
 * KStruct - Autodesk Revit 2024 MCP Proxy Server
 * Giao tiep giua AI (Antigravity, Cursor, Claude Desktop) va Revit API qua KStruct Add-in.
 * Chay tren Node.js thuan, khong phu thuoc thu vien ngoai.
 * Protocol: Model Context Protocol (MCP) JSON-RPC 2.0 qua STDIO -> TCP 127.0.0.1:9878.
 */

const readline = require('readline');
const net = require('net');

const REVIT_HOST = process.env.REVIT_MCP_HOST || '127.0.0.1';
const REVIT_PORT = parseInt(process.env.REVIT_MCP_PORT || '9878', 10);
const TIMEOUT_MS = parseInt(process.env.REVIT_MCP_TIMEOUT_MS || '30000', 10);

function logErr(msg) {
  process.stderr.write(`[Revit-MCP] ${msg}\n`);
}

const TOOLS = [
  {
    name: 'revit_get_model_info',
    description: 'Lay thong tin tong quan mo hinh Revit dang mo: ten file, duong dan, phien ban Revit, Active View, danh sach Level (cao trinh mm), Grid va so luong cau kien ket cau (cot, dam, mong, san, tuong, cot thep, sheet, view).',
    inputSchema: {
      type: 'object',
      properties: {}
    }
  },
  {
    name: 'revit_get_selection',
    description: 'Lay danh sach chi tiet cac doi tuong dang duoc chon tren man hinh Revit: ElementId, UniqueId, Category, Family, Type, Mark, Level, BoundingBox (mm).',
    inputSchema: {
      type: 'object',
      properties: {}
    }
  },
  {
    name: 'revit_query_elements',
    description: 'Tim kiem va loc cau kien trong mo hinh Revit theo Category (StructuralColumns, StructuralFraming, StructuralFoundation, Floors, Walls, Rebar, Grids, Levels, Views, Sheets...), tang (levelName), Family, Type, tu khoa hoac chi trong Active View.',
    inputSchema: {
      type: 'object',
      properties: {
        category: { type: 'string', description: 'Ten Category hoac BuiltInCategory (vd: StructuralColumns, StructuralFraming, StructuralFoundation, Floors, Walls, Rebar, Grids, Levels, Views, Sheets)' },
        levelName: { type: 'string', description: 'Loc theo ten tang (tuy chon)' },
        familyName: { type: 'string', description: 'Loc theo ten Family (tuy chon)' },
        typeName: { type: 'string', description: 'Loc theo ten Type (tuy chon)' },
        nameContains: { type: 'string', description: 'Tu khoa chua trong Name, Family, Type hoac Mark (tuy chon)' },
        activeViewOnly: { type: 'boolean', description: 'Chi tim trong Active View hien tai (mac dinh false)' },
        maxCount: { type: 'integer', description: 'So luong doi tuong toi da tra ve (mac dinh 200, toi da 1000)' }
      }
    }
  },
  {
    name: 'revit_inspect_elements',
    description: 'Doc chi tiet toan bo tham so (Parameters), vi tri hinh hoc (point/curve mm), BoundingBox va thong tin cot thep (Rebar) cua 1 hoac nhieu cau kien theo ElementId.',
    inputSchema: {
      type: 'object',
      properties: {
        elementIds: {
          type: 'array',
          items: { type: 'integer' },
          description: 'Danh sach ElementId cua cac doi tuong Revit can kiem tra'
        }
      },
      required: ['elementIds']
    }
  },
  {
    name: 'revit_measure_and_takeoff',
    description: 'Boc tach khoi luong ket cau tu dong trong Revit: thong ke so luong, the tich be tong (m3), dien tich (m2), chieu dai (m) va khoi luong thep (kg) theo Category va Type.',
    inputSchema: {
      type: 'object',
      properties: {
        category: { type: 'string', description: 'Chi loc theo Category cu the (tuy chon)' },
        levelName: { type: 'string', description: 'Chi loc theo ten tang cu the (tuy chon)' }
      }
    }
  },
  {
    name: 'revit_execute_action',
    description: 'Thuc thi 30+ thao tac Revit & KStruct (trong Transaction an toan): reinforce_column, list_rebar_types, create_rebar_from_curves, select_elements, zoom_to_elements, set_active_view, set_parameter, set_type_parameter, change_type, move_elements, copy_elements, rotate_elements, mirror_elements, pin_elements, create_level, create_grid, create_column, create_beam, create_wall, create_floor, place_family_instance, create_text_note, create_detail_line, delete_elements, list_views, list_family_types, hide_elements, unhide_elements, isolate_elements, reset_temporary_hide_isolate, post_command.',
    inputSchema: {
      type: 'object',
      properties: {
        action: { type: 'string', description: 'Ten action can thuc thi' },
        parameters: { type: 'object', description: 'Tham so cho action (don vi toa do/chieu dai la mm)' }
      },
      required: ['action']
    }
  },
  {
    name: 'revit_run_csharp',
    description: 'Bien dich va thuc thi truc tiep ma C# Revit API 2024 va KStruct API (co san uiApp, uiDoc, doc, args, Mm(), Ft() va tu dong boc Transaction) de thuc hien bat ky lenh/thao tac Revit nao.',
    inputSchema: {
      type: 'object',
      properties: {
        code: { type: 'string', description: 'Than ham C# (co bien uiApp, uiDoc, doc, args; tra ve object/string/Dictionary)' },
        useTransaction: { type: 'boolean', description: 'Tu dong boc trong Transaction (mac dinh true)' },
        transactionName: { type: 'string', description: 'Ten Transaction trong Revit (tuy chon)' },
        usings: { type: 'array', items: { type: 'string' }, description: 'Danh sach namespace using bo sung (tuy chon)' },
        arguments: { type: 'object', description: 'Bien dau vao truyen qua Dictionary args (tuy chon)' }
      },
      required: ['code']
    }
  },
  {
    name: 'revit_batch_execute',
    description: 'Thuc thi hang loat action Revit tuan tu trong 1 lan goi MCP duy nhat (vd: tao nhieu luoi truc, cot, dam, gan tham so).',
    inputSchema: {
      type: 'object',
      properties: {
        actions: {
          type: 'array',
          description: 'Danh sach cac buoc { action: string, parameters: object }',
          items: {
            type: 'object',
            properties: {
              action: { type: 'string' },
              parameters: { type: 'object' }
            },
            required: ['action']
          }
        }
      },
      required: ['actions']
    }
  },
  {
    name: 'revit_get_api_docs',
    description: 'Tra ve tai lieu huong dan va schema tat ca cac action cua KStruct Revit MCP Server.',
    inputSchema: {
      type: 'object',
      properties: {}
    }
  }
];

function sendToRevit(method, params = {}) {
  return new Promise((resolve, reject) => {
    const socket = new net.Socket();
    let responseData = '';
    let isSettled = false;

    socket.setTimeout(TIMEOUT_MS);

    socket.connect(REVIT_PORT, REVIT_HOST, () => {
      const payload = JSON.stringify({
        id: Date.now(),
        method: method,
        params: params
      }) + '\n';
      socket.write(payload);
    });

    socket.on('data', (chunk) => {
      responseData += chunk.toString('utf8');
      if (responseData.includes('\n')) {
        isSettled = true;
        socket.destroy();
        try {
          const parsed = JSON.parse(responseData.trim());
          if (parsed.error) {
            reject(new Error(parsed.error));
          } else {
            resolve(parsed.result);
          }
        } catch (e) {
          reject(new Error(`Loi parse ket qua tu Revit: ${e.message}`));
        }
      }
    });

    socket.on('timeout', () => {
      if (!isSettled) {
        isSettled = true;
        socket.destroy();
        reject(new Error(`Ket noi toi Revit timeout sau ${TIMEOUT_MS / 1000}s`));
      }
    });

    socket.on('error', (err) => {
      if (!isSettled) {
        isSettled = true;
        socket.destroy();
        if (err.code === 'ECONNREFUSED') {
          reject(new Error(`Khong the ket noi toi Revit tai ${REVIT_HOST}:${REVIT_PORT}. Vui long mo Revit 2024 da cai KStruct va kiem tra nut [Ket noi MCP] trong Tab KStruct > Thiet lap.`));
        } else {
          reject(err);
        }
      }
    });
  });
}

function sendJsonRpc(obj) {
  process.stdout.write(JSON.stringify(obj) + '\n');
}

async function handleToolCall(toolName, args) {
  switch (toolName) {
    case 'revit_get_model_info':
      return await sendToRevit('get_model_info', {});
    case 'revit_get_selection':
      return await sendToRevit('get_selection', {});
    case 'revit_query_elements':
      return await sendToRevit('query_elements', args || {});
    case 'revit_inspect_elements':
      return await sendToRevit('inspect_elements', args || {});
    case 'revit_measure_and_takeoff':
      return await sendToRevit('measure_and_takeoff', args || {});
    case 'revit_execute_action':
      return await sendToRevit('execute_action', {
        action: args.action,
        parameters: args.parameters || {}
      });
    case 'revit_batch_execute':
      return await sendToRevit('batch_execute', args || {});
    case 'revit_run_csharp':
      return await sendToRevit('run_csharp', args || {});
    case 'revit_get_api_docs':
      return await sendToRevit('get_api_docs', {});
    default:
      throw new Error(`Tool khong ton tai: ${toolName}`);
  }
}

function startStdioServer() {
  const rl = readline.createInterface({
    input: process.stdin,
    output: process.stdout,
    terminal: false
  });

  logErr(`Server khoi chay, san sang ket noi Revit tai ${REVIT_HOST}:${REVIT_PORT}...`);

  rl.on('line', async (line) => {
    const trimmed = line.trim();
    if (!trimmed) return;

    let req;
    try {
      req = JSON.parse(trimmed);
    } catch (e) {
      return;
    }

    const { id, method, params } = req;

    if (method === 'initialize') {
      sendJsonRpc({
        jsonrpc: '2.0',
        id: id,
        result: {
          protocolVersion: '2024-11-05',
          capabilities: { tools: {} },
          serverInfo: { name: 'kstruct-revit-mcp', version: '1.0.0' }
        }
      });
      return;
    }

    if (method === 'notifications/initialized') return;

    if (method === 'ping') {
      sendJsonRpc({ jsonrpc: '2.0', id: id, result: {} });
      return;
    }

    if (method === 'tools/list') {
      sendJsonRpc({ jsonrpc: '2.0', id: id, result: { tools: TOOLS } });
      return;
    }

    if (method === 'tools/call') {
      const toolName = params ? params.name : null;
      const toolArgs = (params && params.arguments) ? params.arguments : {};
      try {
        const result = await handleToolCall(toolName, toolArgs);
        const textResult = typeof result === 'string' ? result : JSON.stringify(result, null, 2);
        sendJsonRpc({
          jsonrpc: '2.0',
          id: id,
          result: {
            content: [{ type: 'text', text: textResult }],
            isError: false
          }
        });
      } catch (err) {
        sendJsonRpc({
          jsonrpc: '2.0',
          id: id,
          result: {
            content: [{ type: 'text', text: `[Loi Revit MCP] ${err.message}` }],
            isError: true
          }
        });
      }
      return;
    }

    if (id !== undefined) {
      sendJsonRpc({
        jsonrpc: '2.0',
        id: id,
        error: { code: -32601, message: `Method khong duoc ho tro: ${method}` }
      });
    }
  });
}

startStdioServer();
