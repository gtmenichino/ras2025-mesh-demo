<img src="https://github.com/user-attachments/assets/20092630-cc3b-4579-b5b7-93ad1fd242f8" width="30%"/>

# RAS-API

Examples and Documentation of the HEC-RAS API accessible through HEC published RAS NuGet packages. 

## Development Environment Setup

### SDK 
Working in this repository will require the dotnet sdk version commensurate with the *Target Framework* identified in the properties of the .csproj file here. If you don't have the sdk installed already, it's available for free from Microsoft [here.](https://dotnet.microsoft.com/en-us/download)

### NuGet Sources
The official RAS NuGet Repository is available in this repository within the root nuget.config. When running dotnet commands from the root directory, the source will be automatically added. If running from Visual Studio, you will be able to browse the NuGet repository from the Manage NuGet Packages window. The repository is updated, at least,  with every release of RAS desktop. The version numbers of the NuGet package correspond exactly with the version of the desktop software. 

### GDAL
The RAS Geospatial libraries maintain a dependency on GDAL. GDAL is an open source translator library for raster and vector geospatial data formats. More information about it can be found on their [website](https://gdal.org/en/stable/). The HEC-RAS Development Team builds a minimal version of GDAL from source to meet it's needs. That version of GDAL is available [here](https://s3.hecdev.net/ras-public-data/ras-GDAL-3.9.1.zip), and should be added, unzipped, to the root directory of any distribution package as a runtime dependency. For development purposes, RAS will also look in "C:\Work\GDAL" or at the location specified in your "RAS_GDAL" environment variable, if set.   

### IDE/Code Editors
The devolopment of HEC-RAS and this example repository is done primarily using the latest version of Visual Studio, available for download [here](https://visualstudio.microsoft.com/vs/community/). 