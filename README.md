### Windows

直接下载 Releases 执行即可（默认启动 GUI）。

- 首次登录需要 **手动输入验证码**（程序会显示验证码图片）
- 登录成功会保存 `connect.txt` 缓存，后续可直接使用缓存连接
- 如需使用命令行模式，可追加参数：`--cli`

### docker使用指南

```
docker run -d \
  --name ctyun \
  -e APP_USER="你的账号" \
  -e APP_PASSWORD='你的密码' \
  su3817807/ctyun:latest

```
```
非必须参数，使用登录缓存。不写为不适应，1为使用
-e LOAD_CACHE ='1'
```

首次登录需要手动验证码，建议先在桌面环境登录生成 `connect.txt`，并通过卷挂载到容器内，然后设置 `LOAD_CACHE=1` 使用缓存。

### 查看日志检查是否登录并连接成功。

```
docker logs -f ctyun

```


