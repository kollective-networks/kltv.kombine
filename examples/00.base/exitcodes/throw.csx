// Exit code contract: an unhandled exception is the generic failure, exit code 1
int thrower(string[] args){ throw new Exception("forced throw"); }
