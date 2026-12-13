using AttachBox;
if(args.Contains("--test-paste")){PasteChecks.Run();return;}
new NativeProtocol().Run(new Bridge());
