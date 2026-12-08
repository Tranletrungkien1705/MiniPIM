namespace MiniPIM.Models;

public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
public interface IOrgOwned { Guid OrgId { get; set; } }

public enum ProductStatus { Active = 0, Inactive = 1 }

/// <summary>Nhóm sản phẩm (Mst_ProductGroup).</summary>
public class ProductGroup : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>
/// Sản phẩm master (PIM) — port 1:1 từ Mst_Product (Const.Main.cs:1096-1142, Mst_Product.cs:11-83).
/// Nguồn dữ liệu chuẩn cấp cho DMS/WMS/Stamp và cụm màn ProductInformation / ProductInformation_Update / BindDataMst_Product.
/// </summary>
public class Product : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }

    // --- Nhóm cột định danh & phân cấp (TblMst_Product) ---
    public string Code { get; set; } = "";                    // ProductCode — Mã hàng hệ thống (SKU)
    public string? ProductCodeUser { get; set; }              // ProductCodeUser — Mã hàng người dùng nhập
    public string ProductType { get; set; } = "PRODUCT";      // ProductType — Loại hàng: PRODUCT / SERVICE / COMBO
    public string ProductLevelSys { get; set; } = "ROOTPRD";  // ProductLevelSys — Cấp hệ thống: ROOTPRD / BASEPRD / L2PRD
    public string? ProductCodeBase { get; set; }              // ProductCodeBase — Mã hàng gốc cấp Base
    public string? ProductCodeRoot { get; set; }              // ProductCodeRoot — Mã hàng gốc cấp Root
    public string? ProductCodeNetwork { get; set; }           // ProductCodeNetwork — Mã hàng mạng lưới
    public string? ProductDelType { get; set; }               // ProductDelType — Kiểu xóa cấp hàng hóa

    // --- Nhóm cột thông tin chung & phân loại ---
    public string Name { get; set; } = "";                    // ProductName — Tên hàng hóa
    public string? ProductNameEn { get; set; }                // ProductNameEN — Tên tiếng Anh
    public int? GroupId { get; set; }                         // ProductGrpCode — Liên kết ProductGroup
    public string? BrandCode { get; set; }                    // BrandCode — Mã nhãn hiệu
    public string? BrandName { get; set; }                    // mb_BrandName — Tên nhãn hiệu
    public string Uom { get; set; } = "cái";                  // UnitCode — Đơn vị tính cơ bản
    public decimal ValConvert { get; set; } = 1;              // ValConvert — Hệ số quy đổi ĐVT
    public string? Barcode { get; set; }                      // ProductBarCode — Mã vạch
    public string? VatRateCode { get; set; }                  // VATRateCode — Mã thuế suất VAT (VD: VAT10, VAT8, KCT)
    public string? Gtin { get; set; }                         // GTIN — Mã định danh thương phẩm toàn cầu
    public string? SsccType { get; set; }                     // SSCCType — Loại mã SSCC

    // --- Nhóm cột giá, cờ mua/bán & định mức tồn kho ---
    public decimal CostPrice { get; set; }                    // UPBuy — Giá mua
    public decimal SalePrice { get; set; }                    // UPSell — Giá bán
    public string FlagSell { get; set; } = "1";               // FlagSell — Cờ được bán ('1'/'0')
    public string FlagBuy { get; set; } = "1";                // FlagBuy — Cờ được mua ('1'/'0')
    public decimal QtyMinSt { get; set; }                     // QtyMinSt — Tồn kho nhỏ nhất
    public decimal QtyEffSt { get; set; }                     // QtyEffSt — Tồn kho tối ưu
    public decimal QtyMaxSt { get; set; }                     // QtyMaxSt — Tồn kho lớn nhất

    // --- Nhóm cột quản lý kho & thông tin khác ---
    public string FlagSerial { get; set; } = "0";             // FlagSerial — Quản lý theo Serial ('1'/'0')
    public string FlagLot { get; set; } = "0";                // FlagLot — Quản lý theo lô LOT ('1'/'0')
    public string FlagFg { get; set; } = "0";                 // FlagFG — Cờ thành phẩm ('1'/'0')
    public string? ProductStd { get; set; }                   // ProductStd — Tiêu chuẩn chất lượng
    public string? ProductExpiry { get; set; }                // ProductExpiry — Hạn sử dụng (chuỗi tự do theo nguồn)
    public string? ProductQuyCach { get; set; }               // ProductQuyCach — Quy cách đóng gói
    public string? ProductMnfUrl { get; set; }                // ProductMnfUrl — Link quy trình sản xuất
    public string? ProductIntro { get; set; }                 // ProductIntro — Giới thiệu chi tiết sản phẩm
    public string? ProductUserGuide { get; set; }             // ProductUserGuide — Hướng dẫn sử dụng
    public string? ProductDrawing { get; set; }               // ProductDrawing — Bản vẽ kỹ thuật
    public string? ProductOrigin { get; set; }                // ProductOrigin — Xuất xứ

    // --- Nhóm cột ảnh, tệp đính kèm, trường động & ghi chú ---
    public string? ImageUrl { get; set; }                     // Ảnh đại diện chính
    public string? ProductImagePathList { get; set; }         // ProductImagePathList — JSON mảng URL ảnh (tối đa 5 ảnh)
    public string? ProductFilePathList { get; set; }          // ProductFilePathList — JSON mảng tệp đính kèm ({name,path,type})
    public string? ListOfPrdDynamicFieldValue { get; set; }   // ListOfPrdDynamicFieldValue — JSON trường động thông tin bổ sung
    public string? Description { get; set; }                  // Remark — Mô tả / ghi chú

    // --- Trạng thái & dấu vết ---
    public ProductStatus Status { get; set; } = ProductStatus.Active; // FlagActive ('1' = Active, '0' = Inactive)
    public string ApprovalStatus { get; set; } = "Draft";     // Draft -> Review -> Published -> Archived
    public string? SubmittedBy { get; set; }                  // Maker trình duyệt
    public DateTime? SubmittedAtUtc { get; set; }
    public string? ReviewedBy { get; set; }                   // Checker phê duyệt / từ chối
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ApprovalNote { get; set; }
    public decimal WeightGram { get; set; }                   // Trọng lượng đóng gói (gram)
    public decimal LengthCm { get; set; }                     // Chiều dài (cm)
    public decimal WidthCm { get; set; }                      // Chiều rộng (cm)
    public decimal HeightCm { get; set; }                     // Chiều cao (cm)
    public DateTime? DTimeUsed { get; set; }                  // DTimeUsed — Thời điểm đã phát sinh sử dụng (chặn xóa Mst_Product_Delete_InvalidDTimeUsed)
    public string? CustomField1 { get; set; }                 // CustomField1 — Trường mở rộng 1
    public string? CustomField2 { get; set; }                 // CustomField2 — Trường mở rộng 2
    public string? CustomField3 { get; set; }                 // CustomField3 — Trường mở rộng 3
    public string? CustomField4 { get; set; }                 // CustomField4 — Trường mở rộng 4
    public string? CustomField5 { get; set; }                 // CustomField5 — Trường mở rộng 5
    public string? CodeGuid { get; set; }                     // CodeGuid — GUID định danh SP
    public string? CreateBy { get; set; }                     // CreateBy — Người tạo
    public DateTime CreateDTimeUtc { get; set; } = DateTime.UtcNow;   // CreateDTimeUTC — Thời điểm tạo UTC
    public string? LuBy { get; set; }                         // LUBy — Người cập nhật cuối
    public DateTime UpdatedAt { get; set; } = DateTime.Now;           // LUDTimeUTC — Thời điểm cập nhật

    public ProductGroup? Group { get; set; }
    public List<ProductAttribute> Attributes { get; set; } = [];
    public List<BomLine> Bom { get; set; } = [];
    public List<ProductUnit> Units { get; set; } = [];
    public List<ProductVariant> Variants { get; set; } = [];
}

/// <summary>Đơn vị tính quy đổi phụ của sản phẩm (ListUnitCode — ProductInformation.cshtml:388 / ProductInformation_Update.cshtml:680).</summary>
public class ProductUnit : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public string UnitCode { get; set; } = "";                // UnitCode — Tên/mã đơn vị tính quy đổi
    public decimal ValConvert { get; set; } = 1;              // ValConvert — Số lượng quy đổi về ĐVT cơ bản
    public decimal UpBuy { get; set; }                        // UPBuy — Giá mua theo ĐVT quy đổi
    public decimal UpSell { get; set; }                       // UPSell — Giá bán theo ĐVT quy đổi
    public string FlagSell { get; set; } = "1";               // FlagSell — Được bán ('1'/'0')
    public string FlagBuy { get; set; } = "1";                // FlagBuy — Được mua ('1'/'0')
    public string ProductLevelSys { get; set; } = "L2PRD";    // ProductLevelSys — Cấp hàng quy đổi
    public Product Product { get; set; } = null!;
}

/// <summary>Thuộc tính động (Prd_Attribute — AttributeCode / AttributeValue).</summary>
public class ProductAttribute : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public string Name { get; set; } = "";                    // AttributeCode / AttributeName
    public string? Value { get; set; }                        // AttributeValue
    public Product Product { get; set; } = null!;
}

/// <summary>Định mức nguyên vật liệu (Prd_BOM / Prd_BOMUI — ProductIngredient.cshtml): 1 thành phẩm gồm các thành phần.</summary>
public class BomLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }          // thành phẩm
    public string? OrgIdParent { get; set; }                  // OrgIDParent — Đơn vị sản phẩm cha
    public string? ProductCodeParent { get; set; }            // ProductCodeParent — Mã sản phẩm cha
    public string ComponentCode { get; set; } = "";           // ProductCode / mp_ProductCode — Mã hàng thành phần
    public string? ComponentCodeUser { get; set; }            // mp_ProductCodeUser — Mã hàng thành phần hiển thị
    public string ComponentName { get; set; } = "";           // mp_ProductName — Tên hàng thành phần
    public decimal Quantity { get; set; } = 1;                // Qty — Số lượng định mức
    public decimal ScrapPct { get; set; }                     // ScrapPct — Tỷ lệ hao hụt (%)
    public string Uom { get; set; } = "cái";                  // UnitCode — Đơn vị tính thành phần
    public decimal UpBuy { get; set; }                        // mp_UPBuy — Giá mua thành phần
    public decimal UpSell { get; set; }                       // mp_UPSell — Giá bán thành phần
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow; // LogLUDTimeUTC — Thời điểm cập nhật UTC
    public string? LogLUBy { get; set; }                      // LogLUBy — Người cập nhật
    public Product Product { get; set; } = null!;
}

/// <summary>
/// Khách hàng master — port 1:1 từ Mst_Customer (Const.Main.cs:1434-1488, Mst_Customer.cs:11-91).
/// Phục vụ màn MainInformation.cshtml & BindDataMst_Customer.cshtml.
/// </summary>
public class Customer : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }

    // --- Định danh & phân loại khách hàng ---
    public string CustomerCodeSys { get; set; } = "";         // CustomerCodeSys — Mã hệ thống khách hàng
    public string CustomerCode { get; set; } = "";            // CustomerCode — Mã khách hàng (bắt buộc)
    public string CustomerType { get; set; } = "CANHAN";      // CustomerType — Loại KH: CANHAN (Cá nhân) / TOCHUC (Tổ chức)
    public string? CustomerGrpCode { get; set; }              // CustomerGrpCode — Mã nhóm KH (multi, cách nhau dấu phẩy)
    public string? CustomerGrpName { get; set; }              // mcg_CustomerGrpName — Tên nhóm khách hàng
    public string? CustomerSourceCode { get; set; }           // CustomerSourceCode — Mã nguồn khách
    public string? CustomerSourceName { get; set; }           // mcs_CustomerSourceName — Tên nguồn khách
    public string CustomerName { get; set; } = "";            // CustomerName — Tên khách hàng (bắt buộc)
    public string? CustomerNameEn { get; set; }               // CustomerNameEN — Tên tiếng Anh
    public string CustomerGender { get; set; } = "MALE";      // CustomerGender — Giới tính: MALE / FEMALE / OTHER
    public string? NetworkNntFullName { get; set; }           // Network_NNTFullName — Chi nhánh tạo

    // --- Điện thoại, email & địa chỉ hành chính ---
    public string? CustomerPhoneNo { get; set; }              // CustomerPhoneNo — Điện thoại cố định
    public string? CustomerMobilePhone { get; set; }          // CustomerMobilePhone — Điện thoại di động
    public string? CustomerEmail { get; set; }                // CustomerEmail — Email khách hàng
    public string? CustomerAddress { get; set; }              // CustomerAddress — Địa chỉ chi tiết
    public string? ProvinceCode { get; set; }                 // ProvinceCode — Mã Tỉnh/Thành
    public string? ProvinceName { get; set; }                 // mp_ProvinceName — Tên Tỉnh/Thành
    public string? DistrictCode { get; set; }                 // DistrictCode — Mã Quận/Huyện
    public string? DistrictName { get; set; }                 // md_DistrictName — Tên Quận/Huyện
    public string? WardCode { get; set; }                     // WardCode — Mã Phường/Xã
    public string? WardName { get; set; }                     // mw_WardName — Tên Phường/Xã
    public string? AreaCode { get; set; }                     // AreaCode — Mã Khu vực
    public string? AreaName { get; set; }                     // ma_AreaName — Tên Khu vực

    // --- Ảnh đại diện ---
    public string? CustomerAvatarName { get; set; }           // CustomerAvatarName — Tên tệp ảnh đại diện
    public string? CustomerAvatarPath { get; set; }           // CustomerAvatarPath — Đường dẫn/URL ảnh đại diện
    public string? CustomerAvatarSpec { get; set; }           // CustomerAvatarSpec — Chuỗi base64/spec ảnh đại diện
    public string FlagCustomerAvatarPath { get; set; } = "0"; // FlagCustomerAvatarPath — Cờ dùng đường dẫn ảnh ('1'/'0')

    // --- Giấy tờ pháp lý, ngày sinh, ngân hàng ---
    public string? CustomerDateOfBirth { get; set; }          // CustomerDateOfBirth — Ngày sinh / Ngày thành lập (yyyy-MM-dd)
    public string? GovIdType { get; set; }                    // GovIDType — Mã loại giấy tờ (CCCD/CMND/HC/DKKD)
    public string? GovIdTypeName { get; set; }                // mg_GovIDTypeName — Tên loại giấy tờ
    public string? GovIdCardNo { get; set; }                  // GovIDCardNo — Số giấy tờ
    public string? GovIdCardDate { get; set; }                // GovIDCardDate — Ngày cấp giấy tờ
    public string? GovIdCardPlace { get; set; }               // GovIDCardPlace — Nơi cấp giấy tờ
    public string? TaxCode { get; set; }                      // TaxCode — Mã số thuế
    public string? BankCode { get; set; }                     // BankCode — Mã ngân hàng
    public string? BankName { get; set; }                     // BankName — Tên ngân hàng
    public string? BankAccountNo { get; set; }                // BankAccountNo — Số tài khoản ngân hàng

    // --- Người đại diện, người sở hữu & liên hệ ---
    public string? RepresentName { get; set; }                // RepresentName — Người đại diện
    public string? RepresentPosition { get; set; }            // RepresentPosition — Chức vụ người đại diện
    public string? UserCodeOwner { get; set; }                // UserCodeOwner — Tài khoản sở hữu / phụ trách
    public string? ContactName { get; set; }                  // ContactName — Người liên hệ
    public string? ContactPhone { get; set; }                 // ContactPhone — Điện thoại liên hệ
    public string? ContactEmail { get; set; }                 // ContactEmail — Email liên hệ
    public string? Fax { get; set; }                          // Fax — Số Fax
    public string? Facebook { get; set; }                     // Facebook — Tài khoản/Link Facebook

    // --- Thông tin xuất hóa đơn & hợp đồng ---
    public string? InvoiceCustomerName { get; set; }          // InvoiceCustomerName — Người mua hàng hóa đơn
    public string? InvoiceOrgName { get; set; }               // InvoiceOrgName — Tên tổ chức xuất hóa đơn
    public string? InvoiceCustomerAddress { get; set; }       // InvoiceCustomerAddress — Địa chỉ nhận hợp đồng/hóa đơn
    public string? InvoiceEmailSend { get; set; }             // InvoiceEmailSend — Email nhận hợp đồng/hóa đơn
    public string? Mst { get; set; }                          // MST — Mã số thuế xuất hóa đơn

    // --- 6 cờ vai trò khách hàng (MainInformation.cshtml:212-284) ---
    public string FlagDealer { get; set; } = "0";             // FlagDealer — Đại lý ('1'/'0')
    public string FlagSupplier { get; set; } = "0";           // FlagSupplier — Nhà cung cấp ('1'/'0')
    public string FlagShipper { get; set; } = "0";            // FlagShipper — Đơn vị giao hàng ('1'/'0')
    public string FlagEndUser { get; set; } = "1";            // FlagEndUser — Khách hàng cuối ('1'/'0', mặc định '1')
    public string FlagBank { get; set; } = "0";               // FlagBank — Ngân hàng ('1'/'0')
    public string FlagInsurrance { get; set; } = "0";         // FlagInsurrance — Bảo hiểm ('1'/'0')

    // --- Thông tin mở rộng & trạng thái ---
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public string? ListOfCustDynamicFieldValue { get; set; }  // ListOfCustDynamicFieldValue — JSON trường động KH
    public string? Remark { get; set; }                       // Remark — Ghi chú
    public string? Gln { get; set; }                          // GLN — Mã địa điểm toàn cầu
    public string? Coordinates { get; set; }                  // Coordinates — Tọa độ GPS
    public DateTime? DTimeUsed { get; set; }                  // DTimeUsed — Thời điểm phát sinh sử dụng (chặn xóa Mst_Customer_Delete_InvalidDtimeUsedNotNull)
    public string? CreateBy { get; set; }                     // CreateBy — Người tạo
    public string? LuBy { get; set; }                         // LUBy — Người cập nhật cuối
    public string? OrgIdCtmInvoice { get; set; }              // OrgIDCTMInvoice — Mã đơn vị xuất hóa đơn KH
    public string? CtmCodeSysInvoice { get; set; }            // CTMCodeSysInvoice — Mã hệ thống KH xuất hóa đơn
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Địa bàn / Khu vực khách hàng — port 1:1 từ Mst_Area (Const.Main.cs:1418-1432, Mst_Area.cs:9-26, Mst_AreaExt.cs).
/// Phục vụ màn LoadMst_Area.cshtml, Modals.cshtml (#ShowPopupAddArea) và cascading chọn khu vực khách hàng.
/// </summary>
public class MstArea : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string AreaCode { get; set; } = "";                // AreaCode — Mã khu vực (khóa nghiệp vụ)
    public string? AreaCodeUser { get; set; }                 // AreaCodeUser — Mã khu vực người dùng
    public string? AreaCodeParent { get; set; }               // AreaCodeParent — Mã khu vực cha (null/""/"ALL" là gốc)
    public string? AreaBUCode { get; set; }                   // AreaBUCode — Mã đơn vị kinh doanh
    public string? AreaBUPattern { get; set; }                // AreaBUPattern — Chuỗi đường dẫn phân cấp
    public int AreaLevel { get; set; } = 1;                   // AreaLevel — Cấp độ cây địa bàn (1 = gốc)
    public string AreaName { get; set; } = "";                // AreaName — Tên khu vực (bắt buộc)
    public string? AreaDesc { get; set; }                     // AreaDesc — Mô tả khu vực
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow; // LogLUDTimeUTC — Thời điểm cập nhật UTC
    public string? LogLUBy { get; set; }                      // LogLUBy — Người cập nhật
}

/// <summary>
/// Nhóm khách hàng — port 1:1 từ Mst_CustomerGroup (Const.Main.cs:1346-1360, Modals.cshtml:#ShowPopupAddCustomerGroup).
/// </summary>
public class CustomerGroup : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string CustomerGrpCode { get; set; } = "";         // CustomerGrpCode — Mã nhóm khách hàng
    public string? CustomerGrpCodeParent { get; set; }        // CustomerGrpCodeParent — Mã nhóm cha ('ALL' nếu gốc)
    public string? CustomerGrpBUCode { get; set; }            // CustomerGrpBUCode — Mã BU nhóm KH
    public string? CustomerGrpBUPattern { get; set; }         // CustomerGrpBUPattern — Đường dẫn phân cấp nhóm KH
    public int CustomerGrpLevel { get; set; } = 1;            // CustomerGrpLevel — Cấp nhóm KH
    public string CustomerGrpName { get; set; } = "";         // CustomerGrpName — Tên nhóm khách hàng (bắt buộc)
    public string? CustomerGrpDesc { get; set; }              // CustomerGrpDesc — Ghi chú nhóm khách hàng
    public string? AvatarImageName { get; set; }              // ImageName — Tên ảnh đại diện nhóm KH
    public string? AvatarImagePath { get; set; }              // ImagePath/ImageSpec — URL/dữ liệu ảnh nhóm KH
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Nguồn khách hàng — port 1:1 từ Mst_CustomerSource (Const.Main.cs:1377-1391, Modals.cshtml:#ShowPopupAddCustomerSource).
/// </summary>
public class CustomerSource : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string CustomerSourceCode { get; set; } = "";      // CustomerSourceCode — Mã nguồn khách hàng
    public string? CustomerSourceCodeParent { get; set; }     // CustomerSourceCodeParent — Mã nguồn cha ('ALL' nếu gốc)
    public string? CustomerSourceBUCode { get; set; }         // CustomerSourceBUCode — Mã BU nguồn KH
    public string? CustomerSourceBUPattern { get; set; }      // CustomerSourceBUPattern — Đường dẫn phân cấp nguồn KH
    public int CustomerSourceLevel { get; set; } = 1;         // CustomerSourceLevel — Cấp nguồn KH
    public string CustomerSourceName { get; set; } = "";      // CustomerSourceName — Tên nguồn khách hàng (bắt buộc)
    public string? CustomerSourceDesc { get; set; }           // CustomerSourceDesc — Ghi chú nguồn khách hàng
    public string? AvatarImageName { get; set; }              // ImageName — Tên ảnh đại diện nguồn KH
    public string? AvatarImagePath { get; set; }              // ImagePath/ImageSpec — URL/dữ liệu ảnh nguồn KH
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Định nghĩa trường động thông tin bổ sung khách hàng — port 1:1 từ Customer_DynamicField (Const.Main.cs:1312-1320, Customer_DynamicField.cs:10-65).
/// Phục vụ AdditionalInformation.cshtml (#table-information) &amp; Modals.cshtml (#ShowPopupAddInformation / #ShowPopupUpdateInformation).
/// </summary>
public class CustomerDynamicField : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";                    // Code — Mã trường thông tin bổ sung (unique per Org)
    public string Title { get; set; } = "";                   // Title — Tên hiển thị trường thông tin (bắt buộc)
    public int DataType { get; set; } = 1;                    // DataType — 1:String, 2:Int, 3:Double, 4:Bool, 5:DateTime, 6:Date
    public int ControlType { get; set; } = 1;                 // ControlType — 0:Default, 1:TextBox, 3:Select
    public string? DefaultValue { get; set; }                 // DefaultValue — Giá trị mặc định
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Đơn đặt hàng đại lý / PO — port 1:1 từ Ord_Ord_OrderPO (Views/Mst_Product/BindDataOrd_Ord_OrderPO.cshtml:1-197).
/// Lưu đủ 15 cột nghiệp vụ + 2 cột công thức TT sau CK và TT còn lại.
/// </summary>
public class OrderPo : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string OrderPoNo { get; set; } = "";               // OrderPONo — Số đơn hàng (duy nhất trong Org)
    public string? AreaCode { get; set; }                     // AreaCode — Mã vùng thị trường
    public string? AreaName { get; set; }                     // AreaName — Tên vùng thị trường
    public string? DealerCode { get; set; }                   // DealerCode — Mã đại lý
    public string? DealerSubName { get; set; }                // mdls_DealerSubName — Tên đại lý hiển thị
    public string? CustomerCode { get; set; }                 // CustomerCode — Liên kết khách hàng đại lý
    public string? ProductCode { get; set; }                  // ProductCode — Mã hàng hóa chính (nếu gắn SP)
    public string? ProductName { get; set; }                  // ProductName — Tên hàng hóa / tóm tắt đơn
    public decimal TotalValOrdActual { get; set; }            // TotalValOrdActual — Tổng tiền thực tế
    public decimal TotalValDiscountActual { get; set; }       // TotalValDiscountActual — Tiền chiết khấu thực tế
    public decimal TotalVatAmount { get; set; }               // TotalVatAmount — Tổng tiền thuế VAT từ các dòng SKU
    public decimal TotalPriceAfterDiscount { get; set; }      // TotalPriceAfterDiscount = TotalValOrdActual - TotalValDiscountActual
    public decimal TotalValPaid { get; set; }                 // TotalValPaid — Tổng tiền đã thanh toán
    public decimal TotalValRemain { get; set; }               // TotalValRemain = Round(TotalPriceAfterDiscount - TotalValPaid)
    public string OrdStatus { get; set; } = "PENDING";        // OrdStatus — PENDING / APPROVE / DELIVERY / FINISH / CANCEL
    public string? OrderDate { get; set; }                    // OrderDate — Ngày lập đơn (yyyy-MM-dd)
    public string? Remark { get; set; }                       // Remark — Ghi chú đơn hàng
    public string? CreateBy { get; set; }                     // CreateBy — Người lập đơn
    public string? ApprovedBy { get; set; }                   // ApprovedBy — Người duyệt đơn
    public DateTime? ApprovedDTimeUtc { get; set; }           // ApprovedDTimeUTC — Thời điểm duyệt UTC
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<OrderPoDtl> Items { get; set; } = [];
}

/// <summary>
/// Chi tiết dòng hàng đơn đặt hàng đại lý (Ord_Ord_OrderPODtl) — hỗ trợ đơn nhiều dòng SKU,
/// tự động lấy giá theo quy cách (Mst_SpecPrice) và tính VAT + thành tiền từng dòng.
/// </summary>
public class OrderPoDtl : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int OrderPoId { get; set; }                        // Khóa ngoại tới OrderPos.Id
    public string OrderPoNo { get; set; } = "";               // Số đơn hàng PO
    public int LineNo { get; set; } = 1;                      // Thứ tự dòng (1..N)
    public string ProductCode { get; set; } = "";             // Mã SKU hàng hóa
    public string ProductName { get; set; } = "";             // Tên hàng hóa
    public string UnitCode { get; set; } = "cái";             // Đơn vị tính (cái, can 4L, hộp...)
    public decimal Qty { get; set; } = 1;                     // Số lượng đặt
    public decimal UnitPrice { get; set; }                    // Đơn giá áp dụng
    public decimal DiscountAmount { get; set; }               // Tiền chiết khấu dòng
    public decimal VatRate { get; set; } = 10;                // Thuế suất VAT (%)
    public decimal VatAmount { get; set; }                    // Tiền thuế VAT dòng
    public decimal LineSubtotal { get; set; }                 // Thành tiền hàng chưa VAT = Qty * UnitPrice - DiscountAmount
    public decimal LineTotal { get; set; }                    // Tổng thành tiền dòng gồm VAT = LineSubtotal + VatAmount
    public string? Remark { get; set; }                       // Ghi chú dòng hàng

    public OrderPo OrderPo { get; set; } = null!;
}

/// <summary>
/// Bảng giá theo phiên bản / quy cách sản phẩm — port 1:1 từ Mst_SpecPrice (ProductCenter.Common.Models/Mst_SpecPrice.cs).
/// Hỗ trợ thiết lập giá mua/giá bán theo ĐVT quy đổi, khu vực thị trường, nhóm khách hàng và hiệu lực thời gian.
/// </summary>
public class SpecPrice : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string SpecCode { get; set; } = "";                // SpecCode — Mã hàng hóa / quy cách (ProductCode)
    public string? SpecName { get; set; }                     // SpecName — Tên hàng hóa hiển thị
    public string UnitCode { get; set; } = "cái";             // UnitCode — Đơn vị tính áp dụng giá
    public string? AreaCode { get; set; } = "ALL";            // AreaCode — Mã khu vực áp dụng (ALL = toàn quốc)
    public string? CustomerGrpCode { get; set; } = "ALL";     // CustomerGrpCode — Nhóm khách hàng áp dụng (ALL = tất cả)
    public decimal BuyPrice { get; set; }                     // BuyPrice — Giá nhập / giá vốn quy cách
    public decimal SellPrice { get; set; }                    // SellPrice — Giá bán quy cách
    public string CurrencyCode { get; set; } = "VND";         // CurrencyCode — Loại tiền tệ (VND/USD)
    public decimal DiscountVnd { get; set; }                  // DiscountVND — Mức chiết khấu mặc định (VNĐ)
    public string? VatRateCode { get; set; } = "VAT10";       // VATRateCode — Mã thuế suất VAT (VAT10, VAT8, VAT5, VAT0, KCT)
    public string? EffectDTimeStart { get; set; }             // EffectDTimeStart — Ngày bắt đầu hiệu lực (yyyy-MM-dd)
    public string? EffectDTimeEnd { get; set; }               // EffectDTimeEnd — Ngày kết thúc hiệu lực (yyyy-MM-dd)
    public string? Remark { get; set; }                       // Remark — Ghi chú chính sách giá
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hiệu lực ('1'/'0')
    public bool AllowBelowCostOverride { get; set; }          // Cho phép bán dưới giá vốn (có phê duyệt ngoại lệ)
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow; // LogLUDTimeUTC — Thời điểm cập nhật UTC
    public string? LogLUBy { get; set; }                      // LogLUBy — Người cập nhật
}

/// <summary>
/// Định nghĩa nhãn hiển thị trường mở rộng sản phẩm — port 1:1 từ Product_CustomField (Product_CustomField.cs).
/// Ánh xạ CustomField1..5 thành nhãn nghiệp vụ thực tế thay vì hiển thị tên cột thô.
/// </summary>
public class ProductCustomField : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ProductCustomFieldCode { get; set; } = ""; // ProductCustomFieldCode — CustomField1..CustomField5
    public string ProductCustomFieldName { get; set; } = ""; // ProductCustomFieldName — Tên nhãn hiển thị
    public string DbPhysicalType { get; set; } = "NVARCHAR(250)"; // DBPhysicalType — Kiểu dữ liệu vật lý
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái sử dụng ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Tỉnh/Thành phố — port 1:1 từ Mst_Province (Mst_Province.cs:9-20, LoadMst_Province.cshtml).
/// </summary>
public class MstProvince : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ProvinceCode { get; set; } = "";            // ProvinceCode — Mã Tỉnh/Thành phố (khóa nghiệp vụ)
    public string ProvinceName { get; set; } = "";            // ProvinceName — Tên Tỉnh/Thành phố (bắt buộc)
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow; // LogLUDTimeUTC — Thời điểm cập nhật UTC
    public string? LogLUBy { get; set; }                      // LogLUBy — Người cập nhật
}

/// <summary>
/// Quận/Huyện — port 1:1 từ Mst_District (Mst_District.cs:9-22, LoadMst_District.cshtml).
/// </summary>
public class MstDistrict : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string DistrictCode { get; set; } = "";            // DistrictCode — Mã Quận/Huyện
    public string ProvinceCode { get; set; } = "";            // ProvinceCode — Mã Tỉnh/Thành phố cha
    public string DistrictName { get; set; } = "";            // DistrictName — Tên Quận/Huyện
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Phường/Xã — port 1:1 từ Mst_Ward (Mst_Ward.cs:9-19, LoadMst_Ward.cshtml).
/// </summary>
public class MstWard : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string WardCode { get; set; } = "";                // WardCode — Mã Phường/Xã
    public string ProvinceCode { get; set; } = "";            // ProvinceCode — Mã Tỉnh/Thành phố
    public string DistrictCode { get; set; } = "";            // DistrictCode — Mã Quận/Huyện
    public string WardName { get; set; } = "";                // WardName — Tên Phường/Xã
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow;
    public string? LogLUBy { get; set; }
}

/// <summary>
/// Loại giấy tờ tùy thân / pháp lý — port 1:1 từ Mst_GovIDType (Const.Main.cs:1408-1417, Mst_GovIDType.cs:9-24, LoadMst_GovIDType.cshtml).
/// </summary>
public class MstGovIdType : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string GovIdType { get; set; } = "";               // GovIDType — Mã loại giấy tờ (CCCD, CMND, DKKD, HC)
    public string GovIdTypeName { get; set; } = "";           // GovIDTypeName — Tên loại giấy tờ (bắt buộc)
    public string? Remark { get; set; }                       // Remark — Ghi chú
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public DateTime LogLUDTimeUtc { get; set; } = DateTime.UtcNow; // LogLUDTimeUTC — Thời điểm cập nhật UTC
    public string? LogLUBy { get; set; }                      // LogLUBy — Người cập nhật
}

/// <summary>
/// Tài nguyên tệp &amp; hình ảnh (Media Repository / CKFinder Connector) — port 1:1 từ CKFinder (connector.aspx, standalone.aspx, popup.aspx, popups.aspx).
/// Lưu trữ thư mục và tệp đính kèm bền vững trên cả Neon Postgres và SQLite.
/// </summary>
public class MediaAsset : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ResourceType { get; set; } = "Images";      // ResourceType — Nhóm tài nguyên: Images | Files
    public string FolderPath { get; set; } = "/";             // FolderPath — Đường dẫn thư mục ảo (bắt đầu và kết thúc bằng '/')
    public string FileName { get; set; } = "";                // FileName — Tên tệp hoặc tên thư mục
    public string Extension { get; set; } = "";               // Extension — Phần mở rộng viết thường (jpg, png, svg, pdf...)
    public string ContentType { get; set; } = "application/octet-stream"; // ContentType — MIME type
    public long SizeBytes { get; set; }                       // SizeBytes — Dung lượng tệp (byte, tối đa 25MB)
    public bool IsFolder { get; set; }                        // IsFolder — Đánh dấu bản ghi là thư mục
    public string UrlPath { get; set; } = "";                 // UrlPath — Đường dẫn truy cập tệp công khai (/api/v1/media/content/{id})
    public string? ThumbUrl { get; set; }                     // ThumbUrl — Đường dẫn ảnh thu nhỏ
    public string? DataBase64 { get; set; }                   // DataBase64 — Nội dung mã hóa Base64 (an toàn cho Neon Postgres & SQLite)
    public string? Description { get; set; }                  // Description — Mô tả / thẻ alt tài nguyên
    public string? Tags { get; set; }                         // Tags DAM phân cách dấu phẩy (hero,shopee,tiktok,datasheet)
    public string AssetCategory { get; set; } = "Gallery";    // ProductHero | Gallery | Datasheet | Manual | ChannelBanner
    public int WidthPx { get; set; }                          // Chiều rộng ảnh (px)
    public int HeightPx { get; set; }                         // Chiều cao ảnh (px)
    public string? Sha256Hash { get; set; }                   // SHA-256 kiểm tra trùng lặp file
    public string? ProductCode { get; set; }                  // Mã SKU liên kết chính (nếu có)
    public string FlagActive { get; set; } = "1";             // FlagActive — Trạng thái hoạt động ('1'/'0')
    public string? CreateBy { get; set; }                     // CreateBy — Người tải lên
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow; // CreatedAt — Thời điểm tạo UTC
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow; // UpdatedAt — Thời điểm cập nhật UTC
}

/// <summary>Biến thể đa chiều của sản phẩm (Màu sắc × Kích thước / Quy cách).</summary>
public class ProductVariant : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public string SkuCode { get; set; } = "";
    public string Color { get; set; } = "";
    public string Size { get; set; } = "";
    public string? SpecLabel { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public int StockQty { get; set; }
    public string? Barcode { get; set; }
    public string FlagActive { get; set; } = "1";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Product Product { get; set; } = null!;
}

/// <summary>Cấu hình kênh phân phối &amp; luật kiểm định chuẩn dữ liệu đầu ra (Shopee, TikTokShop, Website, MiniDMS...).</summary>
public class MstChannel : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ChannelCode { get; set; } = "";
    public string ChannelName { get; set; } = "";
    public string ChannelType { get; set; } = "Marketplace";   // Marketplace | WebCatalog | Ecosystem
    public int MinImagePx { get; set; } = 800;
    public bool RequireDims { get; set; } = true;
    public bool RequireVat { get; set; } = true;
    public int MinCompleteness { get; set; } = 75;
    public bool AutoSyncOnPublish { get; set; } = true;
    public string FlagActive { get; set; } = "1";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Bản chụp phiên bản bất biến của sản phẩm phục vụ kiểm toán &amp; Rollback.</summary>
public class ProductVersion : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    public string ApprovalStatus { get; set; } = "Published";
    public string SnapshotJson { get; set; } = "{}";
    public string? ChangeSummary { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Nhật ký đồng bộ &amp; Outbox phân phối đa kênh (Shopee, TikTokShop, Lazada, Website, MiniDMS, MiniWMS, QinvoiceLite).</summary>
public class ChannelSyncLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = "";
    public string ChannelCode { get; set; } = "";
    public int CompletenessScore { get; set; }
    public string ReadinessStatus { get; set; } = "READY";    // READY | BLOCKED | SYNCED
    public string? MissingFieldsJson { get; set; }
    public string? PayloadPreviewJson { get; set; }
    public string? SyncedBy { get; set; }
    public DateTime SyncedAtUtc { get; set; } = DateTime.UtcNow;
}
