"""Start an isolated City Ride HTTP API with a temporary database and staff account."""
from contextlib import contextmanager
import pathlib
import socket
import subprocess
import time
import uuid

import journey as j
from operations import Operator
from transport import apphost, local_environment


@contextmanager
def local_api(folder):
    with restartable_api(folder) as (operator, _):
        yield operator


@contextmanager
def restartable_api(folder, **settings):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        j.PORT = sock.getsockname()[1]
    env = local_environment(ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
               Development__UsePostgres="false", DataDirectory=folder,
               ASPNETCORE_URLS=f"http://127.0.0.1:{j.PORT}", Sharing__PublicBaseUrl=f"http://127.0.0.1:{j.PORT}", Dispatch__OfferSeconds="60")
    env.update(settings)
    with open(pathlib.Path(folder) / "host.log", "wb") as log:
        password = "Qr!" + uuid.uuid4().hex
        subprocess.run([apphost(j.DLL), "--bootstrap"], cwd=j.DLL.parents[3],
                       env=dict(env, Bootstrap__User="test-operator", Bootstrap__Password=password),
                       stdout=log, stderr=log, check=True, timeout=60)
        proc = None
        def restart(**changes):
            nonlocal proc
            if proc is not None and proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=20)
            env.update(changes)
            proc = subprocess.Popen([apphost(j.DLL)], env=env, cwd=j.DLL.parents[3], stdout=log, stderr=log)
            for _ in range(100):
                if proc.poll() is not None:
                    raise AssertionError("The test API stopped during startup")
                try:
                    if j.send("/health/ready")[0] == 200:
                        break
                except OSError:
                    pass
                time.sleep(.2)
            else:
                raise AssertionError("The test API did not become ready")
        try:
            restart()
            operator = Operator(j.send)
            operator.login("test-operator", password)
            yield operator, restart
        finally:
            if proc is not None and proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=20)
