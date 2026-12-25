Remove-Item -Path build\VoxlClient\*.pdb -Force -ErrorAction SilentlyContinue

Compress-Archive -Path build\VoxlClient -DestinationPath "build\VoxlClient_${env:VERSION}.${env:RUNTIME}.zip" -Force
