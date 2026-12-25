Name: VoxlClient
Version: %_version
Release: 1
Summary: Native Cross-Platform Remote Desktop Client for Voxl
License: MIT
URL: https://github.com/pengpercy/VoxlClient
Source: https://github.com/pengpercy/VoxlClient/archive/refs/tags/v%_version.tar.gz
Requires: libX11.so.6()(%{__isa_bits}bit)
Requires: libSM.so.6()(%{__isa_bits}bit)
Requires: libicu
Requires: xdg-utils

%define _build_id_links none
%define _binary_payload w9.xzdio

%description
Fast, low-latency native desktop client for tembo/voxl (H.264 over WebSocket).

%install
mkdir -p %{buildroot}/opt/VoxlClient
mkdir -p %{buildroot}/%{_bindir}
mkdir -p %{buildroot}/usr/share/applications
mkdir -p %{buildroot}/usr/share/icons
cp -r %{_topdir}/../../VoxlClient/* %{buildroot}/opt/VoxlClient/
ln -rsf %{buildroot}/opt/VoxlClient/VoxlClient %{buildroot}/%{_bindir}
cp -r %{_topdir}/../_common/applications %{buildroot}/%{_datadir}
cp -r %{_topdir}/../_common/icons %{buildroot}/%{_datadir}
chmod 755 -R %{buildroot}/opt/VoxlClient
chmod 755 %{buildroot}/%{_datadir}/applications/VoxlClient.desktop

%files
%dir /opt/VoxlClient/
/opt/VoxlClient/*
/usr/share/applications/VoxlClient.desktop
/usr/share/icons/*
%{_bindir}/VoxlClient

%changelog
# skip
