"""Local stdio MCP. No model API, browser launch, or Studio game control."""
from typing import Any, Literal
from pydantic import StrictBool, StrictFloat, StrictInt
from mcp.server.fastmcp import FastMCP
from mcp.types import ToolAnnotations
from adapter import EditorControl

mcp = FastMCP('zzz-ui-control')
control = EditorControl()
READ = ToolAnnotations(readOnlyHint=True, destructiveHint=False, openWorldHint=False)
WRITE = ToolAnnotations(readOnlyHint=False, destructiveHint=False, openWorldHint=False)


@mcp.tool(annotations=READ)
def editor_list() -> list[dict[str, Any]]:
    """列出Chrome9223中允许的ZZZ编辑器标签；不返回其他网站。"""
    return control.targets()


@mcp.tool(annotations=WRITE)
def editor_attach(target_id: str | None = None, new_tab: StrictBool = False) -> dict:
    """绑定精确标签，或新开独立编辑页。返回session_id、能力和完整配置；重载后需重新绑定。"""
    return control.attach(target_id, new_tab)


@mcp.tool(annotations=READ)
def editor_state(session_id: str) -> dict:
    """读取当前revision、配置、页面授权范围和预览/历史状态。"""
    return control.state(session_id)


@mcp.tool(annotations=WRITE)
def editor_proposal(session_id: str, proposal: dict[str, Any], action: Literal['validate', 'preview', 'apply'] = 'validate',
                    scopes: list[str] | None = None, request_id: str | None = None) -> dict:
    """校验/预览/应用完整zzz-ui-ai/1提案。预览不提交；preview/apply必须唯一request_id，同ID同内容可查回执，禁止超时盲重发。提案含baseRevision、intent、allowedScopes和config。"""
    return control.proposal(session_id, proposal, action, scopes, request_id)


@mcp.tool(annotations=WRITE)
def editor_history(session_id: str, action: Literal['undo', 'redo', 'cancelPreview'], expected_revision: StrictInt, request_id: str) -> dict:
    """撤销、重做或取消草案；需当前revision。重复同request_id不会再次撤销。"""
    return control.history(session_id, action, expected_revision, request_id)


@mcp.tool(annotations=WRITE)
def editor_configure(session_id: str, action: Literal['scopes', 'seek'], value: list[str] | StrictFloat | StrictInt,
                     expected_revision: StrictInt, request_id: str) -> dict:
    """设置页面授权框(dialogue/time/layout/audio)，或定位预览秒数（吸附到页面帧网格，返回实际秒/帧）。scopes取消草案；不应用配置。"""
    return control.configure(session_id, action, value, expected_revision, request_id)


@mcp.tool(annotations=WRITE)
def editor_export(session_id: str, kind: Literal['config', 'png'] = 'config') -> dict:
    """另存当前提交配置JSON，或调用原页面当前帧透明PNG导出。返回本地文件/哈希；PNG可能包含正在预览的草案。"""
    return control.export(session_id, kind)


@mcp.tool(annotations=READ)
def editor_receipt(request_id: str) -> dict:
    """查询写请求回执。uncertain时先核editor_state，不重复写入。"""
    return control.receipt(request_id)


@mcp.tool(annotations=WRITE)
def editor_close(session_id: str) -> dict:
    """仅关闭本工具新建的标签；有改动须先导出当前配置。用户已有标签不会被关闭。"""
    return control.close(session_id)


if __name__ == '__main__':
    mcp.run(transport='stdio')
