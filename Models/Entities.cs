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
    public string? CreateBy { get; set; }                     // CreateBy — Người tạo
    public DateTime CreateDTimeUtc { get; set; } = DateTime.UtcNow;   // CreateDTimeUTC — Thời điểm tạo UTC
    public DateTime UpdatedAt { get; set; } = DateTime.Now;           // LUDTimeUTC — Thời điểm cập nhật

    public ProductGroup? Group { get; set; }
    public List<ProductAttribute> Attributes { get; set; } = [];
    public List<BomLine> Bom { get; set; } = [];
    public List<ProductUnit> Units { get; set; } = [];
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

/// <summary>Định mức nguyên vật liệu (Prd_BOM): 1 thành phẩm gồm các thành phần.</summary>
public class BomLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int ProductId { get; set; }          // thành phẩm
    public string ComponentCode { get; set; } = "";
    public string ComponentName { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string Uom { get; set; } = "cái";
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
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
