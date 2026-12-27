# #188 KKAFIO v2.0.1 离线修补说明

只适用于 Windows 上 RedDeadDepresso/KKAFIO 的 v2.0.1 Python 源码，作者报告标注的 tree 为 cdd1d3a9ba9f155d71c5c23c78b1ce472e7b3e63。当前 main、MXU 界面和已打包 EXE 均不适用。原件保持原样。

## 在独立源码副本上使用

在副本根目录按 receipt.json 对照四个输入文件和补丁的 SHA256。若有差异就停止。将下方路径换成补丁的绝对路径，先检查，成功后才应用。回退可在同一副本上用 git -c core.autocrlf=false apply -R --check 检查后再用 git -c core.autocrlf=false apply -R。

    git -c core.autocrlf=false apply --check "路径/KKAFIO-v2.0.1.patch"
    git -c core.autocrlf=false apply "路径/KKAFIO-v2.0.1.patch"

备份选择存在的目录，输出到源目录以外的已有目录，使用新的文件名。调用 find_7zip()，在输出目录临时打包，压缩退出码必须为 0，文件非空且 7z t 返回 0 后才改名。Windows 同名冲突保留已有文件。不要并行运行，原工具共用 7zip.json。沿用作者的 Sideloader Modpack 排除项，归档自检无法证明文件齐全或可完整还原。

按同名卸载已禁用。文件名无法证明归属，永久删除可能误删其他作品或共享模组。CLI 共用入口、任务 run 和底层 find_and_remove 均拒绝操作。混合任务在执行到卸载时失败，之前的任务不会回滚。独立 DeleteChara、安装覆盖及其他功能未改。

## 离线验证

通过 git -c core.autocrlf=false apply --check 和三个改动文件的内存编译。读取补丁并在内存应用，抽取相关定义，替代配置加载、日志、7-Zip 定位与进程，在本目录的临时合成文件上调用 CLI 处理函数。16 项通过，详见 receipt.json。12 个备份失败场景均以退出码 1 结束，包括警告、坏包、缺失输出和写入冲突。模拟成功 1 项。卸载 3 项均拒绝，同名不同内容的两份文件字节不变。四份输入源码前后哈希一致。

主线随后补测真实 7-Zip。roundtrip.py 接受 v2.0.1 源码目录和 7z.exe 的完整路径，使用独立临时目录、显式压缩器和替代日志模块。修订后的 CLI 压缩再解压，5 个合成文件的相对路径和字节全部还原，验证了排除规则、拒绝覆盖和拦截按同名卸载。反向应用补丁后原始哈希一致。详见 roundtrip.json。未验自动定位压缩器、完整批处理、GUI、发行 EXE 或真实游戏数据。
