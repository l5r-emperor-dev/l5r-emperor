cmake_minimum_required(VERSION 3.24)
project(Emperor LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
add_library(Table Table.cpp)
if(NOT IOS)
  enable_testing()
  add_executable(TableTests Tests.cpp)
  target_link_libraries(TableTests PRIVATE Table)
  add_test(NAME gestures COMMAND TableTests)
endif()

if(APPLE)
  enable_language(OBJCXX)
  set(CMAKE_OBJCXX_STANDARD 23)
  set(art "${CMAKE_CURRENT_SOURCE_DIR}/../../assets")
  set(resources Table.msl
    ${art}/table/war-room/approved-fortress-hall-b3.png
    ${art}/table/phase-8/navy-mat-v4.png
    ${art}/cards/original-backs/dynasty_back.png
    ${art}/cards/original-backs/fate_back.png)
  foreach(id 3636 229 4840 9879 521 6855 1045 9916 6051 10368)
    list(APPEND resources "${CMAKE_CURRENT_SOURCE_DIR}/../L5R.Client/Content/Published/oracle-l5r-${id}.jpg")
  endforeach()
  set_source_files_properties(${resources} PROPERTIES MACOSX_PACKAGE_LOCATION Resources)
  add_executable(Emperor MACOSX_BUNDLE Apple.mm ${resources})
  target_compile_options(Emperor PRIVATE -fobjc-arc)
  target_link_libraries(Emperor PRIVATE Table "-framework MetalKit" "-framework Metal"
    "-framework QuartzCore" "-framework Foundation" "-framework CoreGraphics")
  set_target_properties(Emperor PROPERTIES MACOSX_BUNDLE_GUI_IDENTIFIER org.l5r.tablepreview
    XCODE_ATTRIBUTE_PRODUCT_BUNDLE_IDENTIFIER org.l5r.tablepreview
    XCODE_ATTRIBUTE_TARGETED_DEVICE_FAMILY "2" XCODE_GENERATE_SCHEME YES)
  if(IOS)
    target_link_libraries(Emperor PRIVATE "-framework UIKit")
    set_target_properties(Emperor PROPERTIES MACOSX_BUNDLE_INFO_PLIST "${CMAKE_CURRENT_SOURCE_DIR}/iPad.plist")
  else()
    target_link_libraries(Emperor PRIVATE "-framework AppKit")
  endif()
endif()
