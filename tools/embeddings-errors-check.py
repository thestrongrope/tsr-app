"""Run by tools/embeddings-check.sh inside the embedding container: when the model or its tokenizer fails, the answer says that it failed and never why."""

import sys
from types import SimpleNamespace

sys.path.insert(0, "/app")
import app

REASON = "/opt/a-private-path"


def fail(*_):
    raise RuntimeError(REASON)


app.get_model = fail
health = app.health()
app.get_model = lambda: SimpleNamespace(model=SimpleNamespace(tokenizer=SimpleNamespace(encode=fail)))
tokens = app.tokens(app.TokenCountRequest(texts=["three short words"]))

if health["status"] != "error" or tokens["exact"] or tokens["counts"] != [3]:
    sys.exit(f"FAIL: a failure is not answered as one: {health} {tokens}")
if REASON in str(health) + str(tokens):
    sys.exit(f"FAIL: the answer gives the reason of a failure: {health} {tokens}")
print("ok: a failure is answered without its reason")
