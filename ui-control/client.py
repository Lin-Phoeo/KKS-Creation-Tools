"""Call the same registered stdio server when a client has not refreshed its tool list."""
import argparse
import asyncio
import json
import os
from pathlib import Path
import sys
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client


async def run():
    parser = argparse.ArgumentParser()
    parser.add_argument('tool', help='list, or an editor_* tool name')
    parser.add_argument('--args-file', help='JSON arguments file, or - for UTF-8 stdin')
    args = parser.parse_args()
    data = {} if not args.args_file else json.loads(sys.stdin.read() if args.args_file == '-' else Path(args.args_file).read_text(encoding='utf-8-sig'))
    server = StdioServerParameters(command=sys.executable, args=['-B', str(Path(__file__).with_name('server.py'))],
                                  env={**os.environ, 'PYTHONIOENCODING': 'utf-8'})
    async with stdio_client(server) as (reader, writer):
        async with ClientSession(reader, writer) as session:
            await session.initialize()
            if args.tool == 'list':
                tools = await session.list_tools()
                result = {'tools': [tool.model_dump(mode='json') for tool in tools.tools]}
                error = False
            else:
                response = await session.call_tool(args.tool, data)
                error = bool(response.isError)
                result = response.structuredContent or {'content': [item.model_dump(mode='json') for item in response.content], 'isError': error}
            print(json.dumps(result, ensure_ascii=False, indent=2))
            return int(error)


if __name__ == '__main__':
    raise SystemExit(asyncio.run(run()))
