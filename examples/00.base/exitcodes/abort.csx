// Exit code contract: an abort is the generic failure, exit code 1
int abort(string[] args){ Msg.PrintAndAbort("forced abort"); return 0; }
